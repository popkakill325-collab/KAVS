using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using KAVS.World;
using KAVS.World.Trees;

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

    static void TerrainChunkRegistryTest()
    {
        var registry = new TerrainChunkRegistry();
        var firstCoord = new Unity.Mathematics.int2(2, -3);
        var secondCoord = new Unity.Mathematics.int2(-4, 5);
        var first = new InfiniteTerrain.Chunk { coord = firstCoord };
        var second = new InfiniteTerrain.Chunk { coord = secondCoord };

        registry.Publish(first);
        bool lookupWorks = registry.Count == 1 &&
                           registry.TryGetValue(firstCoord, out var found) &&
                           ReferenceEquals(found, first);

        registry.BeginActiveScan();
        bool scanStarted = registry.IsActiveScanInProgress;
        bool firstEntryVisited = registry.TryMoveNextActive(out var entry) &&
                                 entry.Key.Equals(firstCoord) &&
                                 ReferenceEquals(entry.Value, first);

        bool publicationBlockedDuringScan = false;
        try
        {
            registry.Publish(second);
        }
        catch (InvalidOperationException)
        {
            publicationBlockedDuringScan = true;
        }

        bool removalBlockedDuringScan = false;
        try
        {
            registry.Remove(firstCoord);
        }
        catch (InvalidOperationException)
        {
            removalBlockedDuringScan = true;
        }

        bool scanFinished = !registry.TryMoveNextActive(out _) &&
                            !registry.IsActiveScanInProgress;
        bool publicationAllowedAfterScan = false;
        try
        {
            registry.Publish(second);
            publicationAllowedAfterScan = registry.Count == 2;
        }
        catch (InvalidOperationException)
        {
            publicationAllowedAfterScan = false;
        }

        bool removedFirst = registry.Remove(firstCoord);
        bool removedSecond = registry.Remove(secondCoord);
        registry.ReturnPooled(second);
        bool poolRoundTrip = registry.PoolCount == 1 &&
                             registry.TryTakePooled(out var pooled) &&
                             ReferenceEquals(pooled, second) &&
                             registry.PoolCount == 0;

        Check("resident chunk registry guards its multi-frame dictionary scan",
            lookupWorks && scanStarted && firstEntryVisited &&
            publicationBlockedDuringScan && removalBlockedDuringScan && scanFinished && publicationAllowedAfterScan &&
            removedFirst && removedSecond,
            "publication/removal is locked only while the active dictionary enumerator is alive");
        Check("resident chunk registry preserves pooled chunk identity",
            poolRoundTrip, "a retired chunk is returned and rented without replacement");
    }

    static object Get(object instance, string name)
    {
        var field = instance.GetType().GetField(name, Flags);
        if (field == null) throw new Exception("Missing field: " + name);
        return field.GetValue(instance);
    }

    static void Set(object instance, string name, object value)
    {
        var field = instance.GetType().GetField(name, Flags);
        if (field == null) throw new Exception("Missing field: " + name);
        field.SetValue(instance, value);
    }

    static object Call(string method, params object[] args)
    {
        var info = typeof(InfiniteTerrain).GetMethod(method, Flags);
        if (info == null) throw new Exception("Missing method: " + method);
        return info.Invoke(terrain, args);
    }

    static object CallMaterialStatic(string method, params object[] args)
    {
        var info = typeof(TerrainMaterialRuntime).GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (info == null) throw new Exception("Missing static method: " + method);
        return info.Invoke(null, args);
    }

    static void TerrainMaterialMappingTest()
    {
        const float chunkSize = 64f;
        float standard = (float)CallMaterialStatic("GetAlignedTerrainTileSize", chunkSize, 1f, 2048);
        float halfScale = (float)CallMaterialStatic("GetAlignedTerrainTileSize", chunkSize, 0.5f, 2048);
        float doubleScale = (float)CallMaterialStatic("GetAlignedTerrainTileSize", chunkSize, 2f, 2048);
        float zeroScale = (float)CallMaterialStatic("GetAlignedTerrainTileSize", chunkSize, 0f, 2048);
        float lowerResolution = (float)CallMaterialStatic("GetAlignedTerrainTileSize", chunkSize, 1f, 1024);

        bool aligned = true;
        float[] sizes = { standard, halfScale, doubleScale, zeroScale, lowerResolution };
        for (int i = 0; i < sizes.Length; i++)
            aligned &= sizes[i] > 0f && Math.Abs(chunkSize / sizes[i] - Math.Round(chunkSize / sizes[i])) < 1e-4f;

        Check("terrain texture density follows source resolution and material scale",
            Math.Abs(standard - 16f) < 1e-4f &&
            Math.Abs(halfScale - 32f) < 1e-4f &&
            Math.Abs(doubleScale - 8f) < 1e-4f &&
            Math.Abs(zeroScale - 16f) < 1e-4f &&
            Math.Abs(lowerResolution - 8f) < 1e-4f && aligned,
            "2048px@1x=" + standard + "m, 2048px@0.5x=" + halfScale +
            "m, 2048px@2x=" + doubleScale + "m, 1024px@1x=" + lowerResolution + "m");

        terrain = new GameObject("Terrain material mapping").AddComponent<InfiniteTerrain>();
        var source = new Material(Shader.Find("Harness/TerrainSource"));
        var albedo = new Texture2D(2048, 2048, TextureFormat.RGBA32, true, false);
        var normal = new Texture2D(2048, 2048, TextureFormat.RGBA32, true, true);
        source.SetTexture("_BaseMap", albedo);
        source.SetTextureScale("_BaseMap", new Vector2(0.5f, 2f));
        source.SetTextureOffset("_BaseMap", new Vector2(0.125f, -0.25f));
        source.SetTexture("_BumpMap", normal);
        source.SetFloat("_BumpScale", 0.65f);
        source.SetFloat("_Metallic", 0.2f);
        source.SetFloat("_Smoothness", 0.7f);
        terrain.terrainGrassMaterial = source;

        Call("SetupUnityTerrain");
        var materialRuntime = Get(terrain, "terrainMaterialRuntime");
        var layersProperty = materialRuntime.GetType().GetProperty("Layers", Flags);
        if (layersProperty == null) throw new Exception("Missing TerrainMaterialRuntime.Layers property.");
        var layers = (TerrainLayer[])layersProperty.GetValue(materialRuntime);
        TerrainLayer grass = layers[TerrainColor.LayerGrass];
        Check("runtime TerrainLayer preserves source textures, UV transforms and surface parameters",
            layers.Length == TerrainColor.LayerCount && layers.Length == 5 &&
            ReferenceEquals(grass.diffuseTexture, albedo) &&
            ReferenceEquals(grass.normalMapTexture, normal) &&
            Math.Abs(grass.tileSize.x - 32f) < 1e-4f &&
            Math.Abs(grass.tileSize.y - 8f) < 1e-4f &&
            Math.Abs(grass.tileOffset.x - 0.125f) < 1e-4f &&
            Math.Abs(grass.tileOffset.y + 0.25f) < 1e-4f &&
            Math.Abs(grass.normalScale - 0.65f) < 1e-4f &&
            Math.Abs(grass.metallic - 0.2f) < 1e-4f &&
            Math.Abs(grass.smoothness - 0.7f) < 1e-4f &&
            grass.smoothnessSource == TerrainLayerSmoothnessSource.ConstantOnly,
            "tileSize=" + grass.tileSize.x + "x" + grass.tileSize.y +
            " offset=" + grass.tileOffset.x + "," + grass.tileOffset.y +
            " normal=" + grass.normalScale + " metallic=" + grass.metallic +
            " smoothness=" + grass.smoothness);
    }

    static int Count(object value)
    {
        return (int)value.GetType().GetProperty("Count").GetValue(value);
    }

    static int Pending()
    {
        int applyQueueCount = Count(Get(terrain, "terrainAlphamapApplyQueue"));
        int applyHead = (int)Get(terrain, "terrainAlphamapApplyHead");
        int pendingAlphamapApplies = Math.Max(0, applyQueueCount - applyHead);

        int syncQueueCount = Count(Get(terrain, "terrainHeightmapSyncQueue"));
        int syncHead = (int)Get(terrain, "terrainHeightmapSyncHead");
        int pendingSyncs = Math.Max(0, syncQueueCount - syncHead);

        int lodQueueCount = Count(Get(terrain, "terrainLodRefreshQueue"));
        int lodHead = (int)Get(terrain, "terrainLodRefreshHead");
        int pendingLodRefreshes = Math.Max(0, lodQueueCount - lodHead);

        int neighborQueueCount = Count(Get(terrain, "terrainNeighborRefreshQueue"));
        int neighborHead = (int)Get(terrain, "terrainNeighborRefreshHead");
        int pendingNeighborRefreshes = Math.Max(0, neighborQueueCount - neighborHead);

        return Count(Get(terrain, "pending")) +
               Count(Get(terrain, "propPending")) +
               pendingAlphamapApplies +
               pendingSyncs +
               pendingLodRefreshes +
               pendingNeighborRefreshes;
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

    static void TreeRepresentationHysteresisTest()
    {
        var active = (IDictionary)Get(Get(terrain, "chunkRegistry"), "active");
        var coord = new Unity.Mathematics.int2(0, 0);
        if (!active.Contains(coord))
        {
            Check("tree representation handoff uses enter/exit hysteresis",
                false, "chunk (0,0) was not resident");
            return;
        }

        object chunk = active[coord];
        bool oldHasProps = (bool)Get(chunk, "hasProps");
        bool oldIndividualMode = (bool)Get(chunk, "hasIndividualTrees");
        Vector3 oldPosition = (Vector3)Get(terrain, "treeInteractionLocalPosition");
        bool initialOutsideEnter, farInsideEnter, farOutsideEnter, nearInsideExit, nearOutsideExit;

        bool WantedAtDistance(float distance, bool hasProps, bool individual)
        {
            Set(chunk, "hasProps", hasProps);
            Set(chunk, "hasIndividualTrees", individual);
            Set(terrain, "treeInteractionLocalPosition",
                new Vector3(terrain.chunkSize + distance, 0f, terrain.chunkSize * 0.5f));
            return (bool)Call("IsIndividualTreesWanted", coord);
        }

        try
        {
            // The test chunk spans [0, chunkSize] in XZ; placing the anchor beyond +X
            // makes the supplied distance equal to the nearest point on its AABB.
            initialOutsideEnter = !WantedAtDistance(
                TreeLODPolicy.NearRepresentationEnter + 1f, false, false);
            farInsideEnter = WantedAtDistance(
                TreeLODPolicy.NearRepresentationEnter - 1f, true, false);
            farOutsideEnter = !WantedAtDistance(
                TreeLODPolicy.NearRepresentationEnter + 1f, true, false);
            nearInsideExit = WantedAtDistance(
                TreeLODPolicy.NearRepresentationExit - 1f, true, true);
            nearOutsideExit = !WantedAtDistance(
                TreeLODPolicy.NearRepresentationExit + 1f, true, true);
        }
        finally
        {
            Set(chunk, "hasProps", oldHasProps);
            Set(chunk, "hasIndividualTrees", oldIndividualMode);
            Set(terrain, "treeInteractionLocalPosition", oldPosition);
        }

        Check("tree representation handoff uses enter/exit hysteresis",
            initialOutsideEnter && farInsideEnter && farOutsideEnter &&
            nearInsideExit && nearOutsideExit,
            "far enters at " + TreeLODPolicy.NearRepresentationEnter +
            " m; near exits at " + TreeLODPolicy.NearRepresentationExit + " m");
    }

    static void TreeRepresentationRefreshQueueTest()
    {
        var active = (IDictionary)Get(Get(terrain, "chunkRegistry"), "active");
        var coord = new Unity.Mathematics.int2(0, 0);
        if (!active.Contains(coord))
        {
            Check("tree representation refresh can be queued for a populated active chunk",
                false, "chunk (0,0) was not resident");
            return;
        }

        object chunk = active[coord];
        var chunkObject = Get(chunk, "go") as GameObject;
        if (chunkObject == null || !chunkObject.activeSelf)
        {
            Check("tree representation refresh can be queued for a populated active chunk",
                false, "chunk (0,0) was not active");
            return;
        }

        object oldKit = Get(terrain, "runtimeTreeKit");
        bool oldTrees = terrain.trees;
        int oldTreeRadius = terrain.treeRadius;
        var oldCenter = (Unity.Mathematics.int2)Get(terrain, "lastCenter");
        bool oldAnchor = (bool)Get(terrain, "hasCollisionAnchor");
        bool oldHasProps = (bool)Get(chunk, "hasProps");
        bool oldIndividualMode = (bool)Get(chunk, "hasIndividualTrees");
        var oldTreeChunk = Get(chunk, "treeChunk") as KAVS.World.Trees.Chopping.KAVSTreeChunk;
        bool oldApplyFailed = oldTreeChunk != null && oldTreeChunk.ApplyFailed;
        KAVS.World.Trees.Chopping.KAVSTreeChunk retryTreeChunk = oldTreeChunk;
        bool createdRetryTreeChunk = false;
        var queue = (IList)Get(terrain, "propQueue");

        try
        {
            terrain.trees = true;
            terrain.treeRadius = 1;
            Set(terrain, "runtimeTreeKit", TreeKit.LoadDefault());
            Set(terrain, "lastCenter", coord);
            Set(terrain, "hasCollisionAnchor", false);
            Set(chunk, "hasProps", true);
            Set(chunk, "hasIndividualTrees", false);
            queue.Clear();
            Set(terrain, "propQueueHead", 0);

            Call("QueueProps", coord);
            bool refreshQueued = queue.Count == 1 &&
                                 ((Unity.Mathematics.int2)queue[0]).Equals(coord);
            bool publishedStatePreserved = (bool)Get(chunk, "hasProps") &&
                                           !(bool)Get(chunk, "hasIndividualTrees");
            Check("tree representation mode changes queue a refresh without clearing published props",
                refreshQueued && publishedStatePreserved,
                "far -> interactive mismatch queued; current far mode remains published");

            queue.Clear();
            Set(terrain, "propQueueHead", 0);
            Set(chunk, "hasIndividualTrees", true);
            Call("QueueProps", coord);
            Check("unchanged tree representation does not queue a redundant Props rebuild",
                queue.Count == 0, "matching published mode is not re-queued");

            if (retryTreeChunk == null)
            {
                retryTreeChunk = chunkObject.AddComponent<KAVS.World.Trees.Chopping.KAVSTreeChunk>();
                createdRetryTreeChunk = true;
            }
            retryTreeChunk.ApplyFailed = true;
            Set(chunk, "treeChunk", retryTreeChunk);
            Set(chunk, "hasProps", true);
            Set(chunk, "hasIndividualTrees", true);
            Call("QueueProps", coord);
            Check("failed tree publication re-queues a Props rebuild even when representation mode is unchanged",
                queue.Count == 1 && ((Unity.Mathematics.int2)queue[0]).Equals(coord),
                "ApplyFailed overrides the hasProps/mode-match early-out");
            retryTreeChunk.ApplyFailed = false;
        }
        finally
        {
            queue.Clear();
            Set(terrain, "propQueueHead", 0);
            Set(chunk, "hasProps", oldHasProps);
            Set(chunk, "hasIndividualTrees", oldIndividualMode);
            if (retryTreeChunk != null)
                retryTreeChunk.ApplyFailed = oldApplyFailed;
            if (createdRetryTreeChunk && retryTreeChunk != null)
                UnityEngine.Object.DestroyImmediate(retryTreeChunk);
            Set(chunk, "treeChunk", oldTreeChunk);
            Set(terrain, "runtimeTreeKit", oldKit);
            terrain.trees = oldTrees;
            terrain.treeRadius = oldTreeRadius;
            Set(terrain, "lastCenter", oldCenter);
            Set(terrain, "hasCollisionAnchor", oldAnchor);
        }
    }

    static bool CollectionContains(object collection, object value)
    {
        if (collection is IDictionary dictionary)
            return dictionary.Contains(value);
        if (collection is IList list)
            return list.Contains(value);

        var method = collection.GetType().GetMethod("Contains", new[] { value.GetType() });
        if (method == null) throw new Exception("Collection does not expose Contains for " + value.GetType().Name);
        return (bool)method.Invoke(collection, new[] { value });
    }

    static bool NativeArrayIsCreated(object value)
    {
        var property = value.GetType().GetProperty("IsCreated");
        if (property == null) throw new Exception("NativeArray stub is missing IsCreated.");
        return (bool)property.GetValue(value);
    }

    static bool TerrainBuffersAreCreated(object buffers)
    {
        return buffers != null &&
               NativeArrayIsCreated(Get(buffers, "heights")) &&
               NativeArrayIsCreated(Get(buffers, "alpha0")) &&
               NativeArrayIsCreated(Get(buffers, "alpha1"));
    }

    static bool TerrainBuffersAreDisposed(object buffers)
    {
        return buffers != null &&
               !NativeArrayIsCreated(Get(buffers, "heights")) &&
               !NativeArrayIsCreated(Get(buffers, "alpha0")) &&
               !NativeArrayIsCreated(Get(buffers, "alpha1"));
    }

    static bool PropBuffersAreCreated(object buffers)
    {
        if (buffers == null) return false;
        string[] fields = { "vertices", "normals", "colors", "uvs", "indices", "info", "trees", "treeInfo", "felledIds" };
        foreach (string field in fields)
            if (!NativeArrayIsCreated(Get(buffers, field))) return false;
        return true;
    }

    static bool PropBuffersAreDisposed(object buffers)
    {
        if (buffers == null) return false;
        string[] fields = { "vertices", "normals", "colors", "uvs", "indices", "info", "trees", "treeInfo", "felledIds" };
        foreach (string field in fields)
            if (NativeArrayIsCreated(Get(buffers, field))) return false;
        return true;
    }

    static void TrackPendingPropsJob(object job)
    {
        ((IList)Get(terrain, "propPending")).Add(job);
        object pendingSet = Get(terrain, "propPendingSet");
        object coord = Get(job, "coord");
        var add = pendingSet.GetType().GetMethod("Add", new[] { coord.GetType() });
        if (add == null) throw new Exception("propPendingSet does not expose Add for its coordinate type.");
        add.Invoke(pendingSet, new[] { coord });
    }

    static void ResetPropsQueue()
    {
        ((IList)Get(terrain, "propQueue")).Clear();
        Set(terrain, "propQueueHead", 0);
    }

    static void TrackPendingTerrainJob(object job)
    {
        ((IList)Get(terrain, "pending")).Add(job);
        object pendingSet = Get(terrain, "pendingSet");
        object coord = Get(job, "coord");
        var add = pendingSet.GetType().GetMethod("Add", new[] { coord.GetType() });
        if (add == null) throw new Exception("pendingSet does not expose Add for its coordinate type.");
        add.Invoke(pendingSet, new[] { coord });
    }

    static void ResetTerrainQueue()
    {
        ((IList)Get(terrain, "queue")).Clear();
        Set(terrain, "queueHead", 0);
    }

    static int ReadIntProperty(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property == null) throw new Exception("Missing property: " + name);
        return (int)property.GetValue(instance);
    }

    static bool ReadBoolProperty(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property == null) throw new Exception("Missing property: " + name);
        return (bool)property.GetValue(instance);
    }

    static bool HasDuplicateReferences(object collection)
    {
        var seen = new ArrayList();
        foreach (object item in (IEnumerable)collection)
        {
            if (seen.Contains(item)) return true;
            seen.Add(item);
        }
        return false;
    }

    static bool TerrainQueuesAndOwnersAreReset(bool expectTerrainPoolEmpty)
    {
        object registry = Get(terrain, "chunkRegistry");
        bool queuesAndSetsEmpty =
            Count(Get(terrain, "pending")) == 0 &&
            Count(Get(terrain, "pendingSet")) == 0 &&
            Count(Get(terrain, "propPending")) == 0 &&
            Count(Get(terrain, "propPendingSet")) == 0 &&
            Count(Get(terrain, "queue")) == 0 &&
            Count(Get(terrain, "propQueue")) == 0 &&
            Count(Get(terrain, "treeSpawnQueue")) == 0 &&
            Count(Get(terrain, "treeSpawnQueued")) == 0 &&
            Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
            Count(Get(terrain, "terrainAlphamapApplySet")) == 0 &&
            Count(Get(terrain, "terrainHeightmapSyncQueue")) == 0 &&
            Count(Get(terrain, "terrainHeightmapSyncSet")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshQueue")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshSet")) == 0 &&
            Count(Get(terrain, "terrainLodRefreshQueue")) == 0 &&
            Count(Get(terrain, "terrainLodRefreshSet")) == 0 &&
            (int)Get(terrain, "queueHead") == 0 &&
            (int)Get(terrain, "propQueueHead") == 0 &&
            (int)Get(terrain, "terrainAlphamapApplyHead") == 0 &&
            (int)Get(terrain, "terrainHeightmapSyncHead") == 0 &&
            (int)Get(terrain, "terrainNeighborRefreshHead") == 0 &&
            (int)Get(terrain, "terrainLodRefreshHead") == 0 &&
            !(bool)Get(terrain, "jobsScheduledThisFrame") &&
            ReadIntProperty(registry, "Count") == 0 &&
            ReadIntProperty(registry, "PoolCount") == 0 &&
            !ReadBoolProperty(registry, "IsActiveScanInProgress") &&
            Count(Get(terrain, "propBufferPool")) == 0;

        int terrainPoolCount = Count(Get(terrain, "terrainBufferPool"));
        return queuesAndSetsEmpty &&
               (!expectTerrainPoolEmpty || terrainPoolCount == 0) &&
               !HasDuplicateReferences(Get(terrain, "terrainBufferPool")) &&
               !HasDuplicateReferences(Get(terrain, "propBufferPool"));
    }

    static void TerrainCompletionFailureRecoveryTest()
    {
        Call("OnEnable");
        Call("ClearAll", true);
        terrain.maxTotalJobsInFlight = 24;
        ResetTerrainQueue();

        // The second parallel-for Schedule is the dependent alphamap job. Fail it after
        // the height job has successfully scheduled, then fail its first Complete barrier.
        Unity.Jobs.IJobParallelForExtensions.ScheduleCallCount = 0;
        Unity.Jobs.IJobParallelForExtensions.FailAtScheduleCall = 2;
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 1;
        var scheduleFault = (object)Call("Schedule", new Unity.Mathematics.int2(1, 1));
        object scheduleFaultBuffers = Get(scheduleFault, "buffers");
        TrackPendingTerrainJob(scheduleFault);
        Check("height Schedule rollback retains a PendingCompletionCleanup owner when Complete fails",
            Get(scheduleFault, "state").ToString() == "PendingCompletionCleanup" &&
            (int)Get(scheduleFault, "completionRecoveryAttempts") == 1 &&
            TerrainBuffersAreCreated(scheduleFaultBuffers) &&
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "height handle was retained; its NativeArrays were neither returned nor disposed");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpJobs");
        Check("Schedule rollback recovery completes before returning its buffers",
            Count(Get(terrain, "pending")) == 0 &&
            !CollectionContains(Get(terrain, "pendingSet"), Get(scheduleFault, "coord")) &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            TerrainBuffersAreCreated(scheduleFaultBuffers),
            "owner record drained only after the later Complete succeeded");
        ResetTerrainQueue();

        // Normal PumpJobs completion failure must not remove the owner record or pool the arrays.
        var normalFault = Call("Schedule", new Unity.Mathematics.int2(2, 1));
        object normalFaultBuffers = Get(normalFault, "buffers");
        TrackPendingTerrainJob(normalFault);
        int poolBeforeFailedComplete = Count(Get(terrain, "terrainBufferPool"));
        int applicationsBeforeFailedComplete = (int)Get(terrain, "applicationsThisFrame");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 1;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpJobs");
        Check("PumpJobs retains pending ownership when normal Complete throws",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforeFailedComplete + 1 &&
            Count(Get(terrain, "pending")) == 1 &&
            CollectionContains(Get(terrain, "pendingSet"), Get(normalFault, "coord")) &&
            Get(normalFault, "state").ToString() == "PendingCompletionCleanup" &&
            TerrainBuffersAreCreated(normalFaultBuffers) &&
            Count(Get(terrain, "terrainBufferPool")) == poolBeforeFailedComplete,
            "failed completion did not recycle or dispose the in-use arrays");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        int applicationsBeforeRecovery = (int)Get(terrain, "applicationsThisFrame");
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpJobs");
        Check("PumpJobs recovery drains the record and then re-queues the coordinate",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforeRecovery + 1 &&
            Count(Get(terrain, "pending")) == 0 &&
            !CollectionContains(Get(terrain, "pendingSet"), Get(normalFault, "coord")) &&
            Count(Get(terrain, "terrainBufferPool")) == poolBeforeFailedComplete + 1 &&
            TerrainBuffersAreCreated(normalFaultBuffers),
            "buffers returned only after recovery; generation retry is queued afterwards");
        ResetTerrainQueue();

        // Rebuild cleanup may keep safely completed arrays in the regular pool.
        var rebuildFault = Call("Schedule", new Unity.Mathematics.int2(3, 1));
        object rebuildFaultBuffers = Get(rebuildFault, "buffers");
        TrackPendingTerrainJob(rebuildFault);
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 3;
        Call("ClearAll", false);
        Check("ClearAll(false) keeps unresolved owner records instead of clearing pending state",
            Count(Get(terrain, "pending")) == 1 &&
            CollectionContains(Get(terrain, "pendingSet"), Get(rebuildFault, "coord")) &&
            Get(rebuildFault, "state").ToString() == "PendingCompletionCleanup" &&
            (int)Get(rebuildFault, "completionRecoveryAttempts") == 3 &&
            TerrainBuffersAreCreated(rebuildFaultBuffers) &&
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "three failed barriers leave the same owner record and live NativeArrays intact");

        int applicationsBeforeExhaustedTerrainPump = (int)Get(terrain, "applicationsThisFrame");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 1;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpJobs");
        Check("exhausted Terrain completion is not polled or charged to the application quota",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforeExhaustedTerrainPump &&
            Unity.Jobs.JobHandle.CompleteFailuresRemaining == 1 &&
            Count(Get(terrain, "pending")) == 1 &&
            TerrainBuffersAreCreated(rebuildFaultBuffers),
            "exhausted owner stayed retained; PumpJobs did not call Complete or spend an application slot");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Call("ClearAll", false);
        Check("a later explicit ClearAll opens a new bounded recovery window and returns buffers to the pool",
            Count(Get(terrain, "pending")) == 0 &&
            !CollectionContains(Get(terrain, "pendingSet"), Get(rebuildFault, "coord")) &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            TerrainBuffersAreCreated(rebuildFaultBuffers),
            "rebuild recovery preserves the existing buffer-pool policy");
        ResetTerrainQueue();

        // OnDisable uses the same bounded barrier, but recovered buffers must be disposed.
        var disableFault = Call("Schedule", new Unity.Mathematics.int2(4, 1));
        object disableFaultBuffers = Get(disableFault, "buffers");
        TrackPendingTerrainJob(disableFault);
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 3;
        Call("OnDisable");
        Check("OnDisable retains an unresolved PendingJob and never disposes its live arrays",
            Count(Get(terrain, "pending")) == 1 &&
            CollectionContains(Get(terrain, "pendingSet"), Get(disableFault, "coord")) &&
            TerrainBuffersAreCreated(disableFaultBuffers) &&
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "unresolved completion is visible and safely retained instead of lost");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Call("OnEnable");
        // OnEnable marks a rebuild; LateUpdate's first action is ClearAll(false).
        // The original OnDisable disposal intent must not be downgraded by that pass.
        Call("ClearAll", false);
        Check("re-enabled cleanup completes its barrier before disposing disable-time buffers",
            Count(Get(terrain, "pending")) == 0 &&
            !CollectionContains(Get(terrain, "pendingSet"), Get(disableFault, "coord")) &&
            TerrainBuffersAreDisposed(disableFaultBuffers) &&
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "the retained record owns the arrays until Complete succeeds, then Dispose runs");

        ResetTerrainQueue();
        Call("OnDisable");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Unity.Jobs.IJobParallelForExtensions.FailAtScheduleCall = 0;
        terrain.maxTotalJobsInFlight = 12;
    }

    static object CreateStagedTerrainApply(Unity.Mathematics.int2 coord)
    {
        ResetTerrainQueue();
        Set(terrain, "lastCenter", coord);
        var job = Call("Schedule", coord);
        ((Unity.Jobs.JobHandle)Get(job, "handle")).Complete();
        Call("FinishTerrain", job);

        var queue = (IList)Get(terrain, "terrainAlphamapApplyQueue");
        for (int i = 0; i < queue.Count; i++)
        {
            object apply = queue[i];
            if (((Unity.Mathematics.int2)Get(apply, "coord")).Equals(coord))
                return apply;
        }
        throw new Exception("FinishTerrain did not transfer a matching staged alphamap apply record.");
    }

    static void BeginTerrainApplyBudget(float milliseconds, float timeAdvancePerBatch)
    {
        terrain.mainThreadWorkBudgetMilliseconds = milliseconds;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        TerrainData.SetAlphamapsTimeAdvanceSeconds = timeAdvancePerBatch;
    }

    static object CreatePendingPropsJob(Unity.Mathematics.int2 coord)
    {
        ResetPropsQueue();
        Set(terrain, "lastCenter", coord);
        object chunk = Call("RentChunk", coord);
        var go = Get(chunk, "go") as GameObject;
        if (go == null) throw new Exception("RentChunk did not create a GameObject.");
        go.SetActive(true);

        object registry = Get(terrain, "chunkRegistry");
        registry.GetType().GetMethod("Publish", Flags).Invoke(registry, new[] { chunk });

        object job = Call("ScheduleProps", chunk);
        TrackPendingPropsJob(job);
        return job;
    }

    static void PropsCompletionFailureRecoveryTest()
    {
        Call("OnEnable");
        Call("ClearAll", true);
        Call("Setup");
        terrain.maxTotalJobsInFlight = 24;
        ResetPropsQueue();

        // Normal PumpProps completion failure must retain the exact record and NativeArrays.
        object pumpFault = CreatePendingPropsJob(new Unity.Mathematics.int2(12, 4));
        object pumpBuffers = Get(pumpFault, "buffers");
        int poolBefore = Count(Get(terrain, "propBufferPool"));
        int applicationsBeforePropsFailure = (int)Get(terrain, "applicationsThisFrame");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 1;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpProps");
        Check("PumpProps retains PropBuffers and the owner record when Complete throws",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforePropsFailure + 1 &&
            Count(Get(terrain, "propPending")) == 1 &&
            CollectionContains(Get(terrain, "propPendingSet"), Get(pumpFault, "coord")) &&
            Get(pumpFault, "state").ToString() == "PendingCompletionCleanup" &&
            PropBuffersAreCreated(pumpBuffers) &&
            Count(Get(terrain, "propBufferPool")) == poolBefore &&
            !CollectionContains(Get(terrain, "propBufferPool"), pumpBuffers),
            "failed completion kept the PropBuffers out of the reuse pool and preserved propPending ownership");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        int applicationsBeforePropsRecovery = (int)Get(terrain, "applicationsThisFrame");
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpProps");
        Check("PumpProps recovery returns Props buffers only after a successful Complete",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforePropsRecovery + 1 &&
            Count(Get(terrain, "propPending")) == 0 &&
            !CollectionContains(Get(terrain, "propPendingSet"), Get(pumpFault, "coord")) &&
            Count(Get(terrain, "propBufferPool")) == poolBefore + 1 &&
            CollectionContains(Get(terrain, "propBufferPool"), pumpBuffers) &&
            PropBuffersAreCreated(pumpBuffers) &&
            CollectionContains(Get(terrain, "propQueue"), Get(pumpFault, "coord")),
            "recovered buffers returned once and coordinate was re-queued for a fresh Props generation");

        // ClearAll must retain Props owners through repeated Complete failure and dispose only
        // after a later explicit cleanup pass can cross the completion barrier.
        Call("ClearAll", true);
        Call("Setup");
        object clearFault = CreatePendingPropsJob(new Unity.Mathematics.int2(13, 4));
        object clearBuffers = Get(clearFault, "buffers");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 3;
        Call("ClearAll", false);
        Check("ClearAll(false) retains unresolved Props owner and live arrays",
            Count(Get(terrain, "propPending")) == 1 &&
            CollectionContains(Get(terrain, "propPendingSet"), Get(clearFault, "coord")) &&
            Get(clearFault, "state").ToString() == "PendingCompletionCleanup" &&
            (int)Get(clearFault, "completionRecoveryAttempts") == 3 &&
            PropBuffersAreCreated(clearBuffers) &&
            !CollectionContains(Get(terrain, "propBufferPool"), clearBuffers),
            "bounded failures leave PendingProps as the sole live NativeArray owner");

        int applicationsBeforeExhaustedPropsPump = (int)Get(terrain, "applicationsThisFrame");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 1;
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpProps");
        Check("exhausted Props completion is not polled or charged to the application quota",
            (int)Get(terrain, "applicationsThisFrame") == applicationsBeforeExhaustedPropsPump &&
            Unity.Jobs.JobHandle.CompleteFailuresRemaining == 1 &&
            Count(Get(terrain, "propPending")) == 1 &&
            PropBuffersAreCreated(clearBuffers),
            "exhausted owner stayed retained; PumpProps did not call Complete or spend an application slot");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Call("ClearAll", false);
        Check("later ClearAll disposes Props arrays after completion instead of losing the owner",
            Count(Get(terrain, "propPending")) == 0 &&
            Count(Get(terrain, "propPendingSet")) == 0 &&
            PropBuffersAreDisposed(clearBuffers) &&
            Count(Get(terrain, "propBufferPool")) == 0,
            "the prior ClearAll disposal intent survived; buffers disposed only after Complete succeeded");

        // The disable path must keep the same disposition across a subsequent enable/rebuild.
        Call("Setup");
        object disableFault = CreatePendingPropsJob(new Unity.Mathematics.int2(14, 4));
        object disableBuffers = Get(disableFault, "buffers");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 3;
        Call("OnDisable");
        Check("OnDisable retains unresolved Props owner instead of disposing live arrays",
            Count(Get(terrain, "propPending")) == 1 &&
            CollectionContains(Get(terrain, "propPendingSet"), Get(disableFault, "coord")) &&
            PropBuffersAreCreated(disableBuffers) &&
            !CollectionContains(Get(terrain, "propBufferPool"), disableBuffers),
            "failed OnDisable completion left its original PendingProps record and backing arrays intact");

        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
        Call("OnEnable");
        Call("ClearAll", false);
        Check("re-enabled ClearAll disposes Props arrays after recovering the retained owner",
            Count(Get(terrain, "propPending")) == 0 &&
            Count(Get(terrain, "propPendingSet")) == 0 &&
            PropBuffersAreDisposed(disableBuffers) &&
            Count(Get(terrain, "propBufferPool")) == 0,
            "OnDisable dispose intent survived the next rebuild cleanup pass");

        ResetPropsQueue();
        Call("OnDisable");
        Unity.Jobs.JobHandle.CompleteFailuresRemaining = 0;
    }

    static void TerrainStagingFailureAndClearTests()
    {
        Call("OnEnable");
        Call("ClearAll", true);
        Call("Setup");
        terrain.maxTotalJobsInFlight = 12;
        float previousBudget = terrain.mainThreadWorkBudgetMilliseconds;
        TerrainData.SetAlphamapsTimeAdvanceSeconds = 0f;
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(0, 0));

        // One successful 32-row upload followed by an injected second-call failure.
        var partialApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(0, 0));
        object partialBuffers = Get(partialApply, "buffers");
        var partialChunk = Get(partialApply, "chunk");
        var partialData = Get(partialChunk, "terrainData") as TerrainData;
        partialData.failAlphamapOnAttempt = 2;
        BeginTerrainApplyBudget(4f, 0f);
        Call("PumpTerrainAlphamapApply");
        Check("partial alphamap failure releases the staging chunk and buffers exactly once",
            partialData.alphamapUploadAttempts == 2 &&
            partialData.alphamapUploadCalls == 1 &&
            partialData.alphamapRowsUploaded == 32 &&
            !CollectionContains(Get(terrain, "terrainAlphamapApplySet"), Get(partialApply, "coord")) &&
            Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            CollectionContains(Get(terrain, "terrainBufferPool"), partialBuffers) &&
            !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), Get(partialApply, "coord")) &&
            CollectionContains(Get(terrain, "queue"), Get(partialApply, "coord")),
            "32 rows succeeded; the failing batch aborted staging, returned buffers once and queued retry");
        Call("ClearAll", true);

        // A coordinate that leaves the preload radius after Job completion but before
        // FinishTerrain must be dropped before a Terrain chunk is created.
        var staleJobCoord = new Unity.Mathematics.int2(1, 0);
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(0, 0));
        var staleJob = Call("Schedule", staleJobCoord);
        object staleJobBuffers = Get(staleJob, "buffers");
        ((Unity.Jobs.JobHandle)Get(staleJob, "handle")).Complete();
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(100, 100));
        Call("FinishTerrain", staleJob);
        Check("stale completed Job is dropped before chunk creation and returns buffers",
            Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
            Count(Get(terrain, "terrainAlphamapApplySet")) == 0 &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            CollectionContains(Get(terrain, "terrainBufferPool"), staleJobBuffers) &&
            !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), staleJobCoord),
            "completed but no-longer-wanted coordinate never created or published a Terrain chunk");
        Call("ClearAll", true);

        // A coordinate that leaves the preload radius during staging must not publish.
        var staleApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(1, 0));
        object staleBuffers = Get(staleApply, "buffers");
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(100, 100));
        BeginTerrainApplyBudget(4f, 0f);
        Call("PumpTerrainAlphamapApply");
        Check("stale staged coordinate is dropped without publishing and returns its buffers",
            !CollectionContains(Get(terrain, "terrainAlphamapApplySet"), Get(staleApply, "coord")) &&
            Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            CollectionContains(Get(terrain, "terrainBufferPool"), staleBuffers) &&
            !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), Get(staleApply, "coord")),
            "stale coordinate released staging and never entered the resident registry");
        Call("ClearAll", true);
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(0, 0));

        // ClearAll must release a staged record before, after one, and after three 32-row batches.
        int[] completedBatches = { 0, 1, 3 };
        for (int i = 0; i < completedBatches.Length; i++)
        {
            int requestedBatches = completedBatches[i];
            var coord = new Unity.Mathematics.int2(2 + i, 0);
            var apply = CreateStagedTerrainApply(coord);
            object buffers = Get(apply, "buffers");
            var chunk = Get(apply, "chunk");
            var data = Get(chunk, "terrainData") as TerrainData;

            if (requestedBatches > 0)
            {
                float advance = requestedBatches == 1 ? 0.002f : 0.0004f;
                BeginTerrainApplyBudget(1f, advance);
                Call("PumpTerrainAlphamapApply");
            }

            int actualBatches = data.alphamapUploadCalls;
            int expectedRows = requestedBatches * 32;
            bool stagingAdvancedAsRequested = actualBatches == requestedBatches &&
                                              data.alphamapRowsUploaded == expectedRows &&
                                              (int)Get(apply, "nextRow") == expectedRows;
            Call("ClearAll", false);
            Check("ClearAll(false) releases staging after " + requestedBatches + " alphamap batches",
                stagingAdvancedAsRequested &&
                Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
                Count(Get(terrain, "terrainAlphamapApplySet")) == 0 &&
                Count(Get(terrain, "terrainBufferPool")) == 1 &&
                CollectionContains(Get(terrain, "terrainBufferPool"), buffers) &&
                !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), coord),
                "rows uploaded=" + data.alphamapRowsUploaded + "; staging set/queue cleared; one buffer set returned");
            ResetTerrainQueue();
        }
        Call("ClearAll", true);

        // ClearAll must also destroy a fully uploaded, but not yet synchronized, staging chunk.
        var syncClearApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(0, 1));
        object syncClearBuffers = Get(syncClearApply, "buffers");
        object syncClearChunk = Get(syncClearApply, "chunk");
        var syncClearData = Get(syncClearChunk, "terrainData") as TerrainData;
        BeginTerrainApplyBudget(4f, 0f);
        Call("PumpTerrainAlphamapApply");
        bool syncClearQueued = CollectionContains(Get(terrain, "terrainHeightmapSyncSet"), Get(syncClearApply, "coord")) &&
                               syncClearData.alphamapRowsUploaded == 128 &&
                               CollectionContains(Get(terrain, "terrainBufferPool"), syncClearBuffers);
        Call("ClearAll", false);
        Check("ClearAll(false) destroys completed alphamap staging before heightmap sync",
            syncClearQueued &&
            Count(Get(terrain, "terrainHeightmapSyncQueue")) == 0 &&
            Count(Get(terrain, "terrainHeightmapSyncSet")) == 0 &&
            Count(Get(terrain, "terrainBufferPool")) == 1 &&
            CollectionContains(Get(terrain, "terrainBufferPool"), syncClearBuffers) &&
            !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), Get(syncClearApply, "coord")),
            "unsynchronized Terrain never became resident; staging queue/set cleared");
        Call("ClearAll", true);

        // Finish a full alphamap, then inject failure at the final SyncHeightmap barrier.
        var syncApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(0, 1));
        object syncBuffers = Get(syncApply, "buffers");
        var syncChunk = Get(syncApply, "chunk");
        var syncData = Get(syncChunk, "terrainData") as TerrainData;
        BeginTerrainApplyBudget(4f, 0f);
        Call("PumpTerrainAlphamapApply");
        bool queuedForSync = CollectionContains(Get(terrain, "terrainHeightmapSyncSet"), Get(syncApply, "coord")) &&
                             Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
                             syncData.alphamapRowsUploaded == 128 &&
                             CollectionContains(Get(terrain, "terrainBufferPool"), syncBuffers);
        syncData.syncHeightmapFailuresRemaining = 1;
        Set(terrain, "lastCenter", new Unity.Mathematics.int2(0, 1));
        Set(terrain, "mainThreadWorkStartTime", Time.realtimeSinceStartupAsDouble);
        Call("PumpTerrainHeightmapSync");
        Check("SyncHeightmap failure destroys the unready chunk and queues retry",
            queuedForSync &&
            syncData.syncHeightmapAttempts == 1 &&
            !syncData.heightmapSynchronized &&
            !CollectionContains(Get(terrain, "terrainHeightmapSyncSet"), Get(syncApply, "coord")) &&
            Count(Get(terrain, "terrainHeightmapSyncQueue")) == 0 &&
            !CollectionContains(Get(Get(terrain, "chunkRegistry"), "active"), Get(syncApply, "coord")) &&
            CollectionContains(Get(terrain, "queue"), Get(syncApply, "coord")) &&
            CollectionContains(Get(terrain, "terrainBufferPool"), syncBuffers),
            "heightmap publication barrier failed; no resident chunk escaped; coordinate queued for retry");
        
        TerrainData.SetAlphamapsTimeAdvanceSeconds = 0f;
        terrain.mainThreadWorkBudgetMilliseconds = previousBudget;
        ResetTerrainQueue();
        Call("ClearAll", true);
        Check("ClearAll after abort leaves all Terrain queue heads, sets and owners reset",
            TerrainQueuesAndOwnersAreReset(true),
            "all pending/staging/refresh collections drained; buffer pools have no duplicate references");
        Call("OnDisable");

        // OnDisable with a partially uploaded alphamap must dispose its buffers and clear all staging state.
        Call("OnEnable");
        Call("Setup");
        var disableApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(0, 0));
        object disableBuffers = Get(disableApply, "buffers");
        var disableData = Get(Get(disableApply, "chunk"), "terrainData") as TerrainData;
        BeginTerrainApplyBudget(1f, 0.002f);
        Call("PumpTerrainAlphamapApply");
        bool disableApplyWasPartial = disableData.alphamapRowsUploaded == 32 &&
                                      Count(Get(terrain, "terrainAlphamapApplyQueue")) == 1;
        Call("OnDisable");
        Check("OnDisable disposes partial alphamap staging and resets every queue/set/head",
            disableApplyWasPartial &&
            TerrainBuffersAreDisposed(disableBuffers) &&
            TerrainQueuesAndOwnersAreReset(true),
            "one batch had uploaded; OnDisable disposed its owner and left no queued or pooled duplicate");

        // Rebuild while a multi-frame active registry scan is in flight.
        Call("OnEnable");
        Call("Setup");
        object registry = Get(terrain, "chunkRegistry");
        var activeChunk = Call("RentChunk", new Unity.Mathematics.int2(3, 3));
        registry.GetType().GetMethod("Publish", Flags).Invoke(registry, new[] { activeChunk });
        registry.GetType().GetMethod("BeginActiveScan", Flags).Invoke(registry, null);
        bool scanWasLive = ReadBoolProperty(registry, "IsActiveScanInProgress");
        Call("ClearAll", false);
        Check("rebuild ClearAll cancels the active registry scan before removing resident chunks",
            scanWasLive &&
            !ReadBoolProperty(registry, "IsActiveScanInProgress") &&
            TerrainQueuesAndOwnersAreReset(false),
            "active scan disposed before dictionary removal; resident and pooled registries are empty");

        // OnDisable at the post-alphamap/pre-SyncHeightmap stage must release the sync queue owner.
        var disableSyncApply = CreateStagedTerrainApply(new Unity.Mathematics.int2(0, 1));
        object disableSyncBuffers = Get(disableSyncApply, "buffers");
        BeginTerrainApplyBudget(4f, 0f);
        Call("PumpTerrainAlphamapApply");
        bool disableSyncWasQueued = Count(Get(terrain, "terrainHeightmapSyncQueue")) == 1 &&
                                    Count(Get(terrain, "terrainHeightmapSyncSet")) == 1 &&
                                    CollectionContains(Get(terrain, "terrainBufferPool"), disableSyncBuffers);
        Call("OnDisable");
        Check("OnDisable at heightmap-sync staging disposes buffers and drains all cleanup state",
            disableSyncWasQueued &&
            TerrainBuffersAreDisposed(disableSyncBuffers) &&
            TerrainQueuesAndOwnersAreReset(true),
            "unsynchronized chunk destroyed; sync queue/head/set and both pools cleared");

        TerrainData.SetAlphamapsTimeAdvanceSeconds = 0f;
        terrain.mainThreadWorkBudgetMilliseconds = previousBudget;

        // After all injected abort and teardown cases, the same runtime must stream again to a stable state.
        Call("OnEnable");
        bool resettled = Settle(900);
        bool noRemainingSurfaceOrStagingWork =
            Pending() == 0 &&
            (int)Get(terrain, "queueHead") >= Count(Get(terrain, "queue")) &&
            (int)Get(terrain, "propQueueHead") >= Count(Get(terrain, "propQueue")) &&
            Count(Get(terrain, "terrainAlphamapApplyQueue")) == 0 &&
            Count(Get(terrain, "terrainAlphamapApplySet")) == 0 &&
            Count(Get(terrain, "terrainHeightmapSyncQueue")) == 0 &&
            Count(Get(terrain, "terrainHeightmapSyncSet")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshQueue")) == 0 &&
            Count(Get(terrain, "terrainLodRefreshQueue")) == 0 &&
            ReadIntProperty(Get(terrain, "chunkRegistry"), "Count") > 0;
        Check("Terrain runtime returns to a settled streamed world after all injected aborts",
            resettled && noRemainingSurfaceOrStagingWork,
            "resident chunks rebuilt; no pending jobs, surface/props work, alphamap or heightmap sync staging");

        Call("OnDisable");
        Check("final OnDisable after recovered streaming leaves every owner and pool clean",
            TerrainQueuesAndOwnersAreReset(true),
            "all queues/sets/heads and registry records cleared; no pooled duplicates or live Terrain buffers");
    }

    static void TerrainStreamingTest()
    {
        var worldObject = new GameObject("TerrainWorld");
        terrain = worldObject.AddComponent<InfiniteTerrain>();
        var target = new GameObject("TerrainPlayer");
        target.transform.position = new Vector3(40f, 60f, 40f);
        terrain.target = target.transform;
        terrain.viewRadius = 5;
        terrain.terrainPreloadMargin = 1;
        terrain.unloadMargin = 1;
        terrain.treeRadius = 1;
        terrain.maxJobsInFlight = 6;
        terrain.maxApplicationsPerSystemPerFrame = 4;
        terrain.terrainHeightmapPixelError = 4f;
        terrain.terrainHeightmapMaximumLOD = 0;

        float nearPixelError = (float)Call("GetTerrainPixelError", new Unity.Mathematics.int2(0, 0), new Unity.Mathematics.int2(0, 0));
        float middlePixelError = (float)Call("GetTerrainPixelError", new Unity.Mathematics.int2(3, 0), new Unity.Mathematics.int2(0, 0));
        float farPixelError = (float)Call("GetTerrainPixelError", new Unity.Mathematics.int2(22, 0), new Unity.Mathematics.int2(0, 0));
        Check("Terrain LOD error increases gradually with distance",
            Math.Abs(nearPixelError - 4f) < 1e-4f &&
            middlePixelError > nearPixelError && middlePixelError < farPixelError &&
            Math.Abs(farPixelError - 16f) < 1e-4f,
            "near=" + nearPixelError + " middle=" + middlePixelError + " far=" + farPixelError);

        object stagingChunk = Call("RentChunk", new Unity.Mathematics.int2(3, -2));
        var stagingObject = Get(stagingChunk, "go") as GameObject;
        Check("Terrain staging chunks stay hidden before heightmap synchronization",
            stagingObject != null && !stagingObject.activeSelf,
            "new/reused tile remains inactive until PumpTerrainHeightmapSync publishes it");
        Call("DestroyChunk", stagingChunk);

        Call("OnEnable");
        bool settled = Settle(900);
        Check("Terrain streaming settles with no queued work", settled, "pending jobs=" + Pending());
        Check("Terrain LOD and neighbor refresh queues drain after streaming",
            Count(Get(terrain, "terrainLodRefreshQueue")) == 0 &&
            Count(Get(terrain, "terrainNeighborRefreshQueue")) == 0,
            "LOD and neighbor refresh queues are empty after settle");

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
        var preparedActive = (IDictionary)Get(Get(terrain, "chunkRegistry"), "active");
        var preparedChunk = preparedActive[new Unity.Mathematics.int2(6, 0)];
        var preparedObject = Get(preparedChunk, "go") as GameObject;
        var preparedData = Get(preparedChunk, "terrainData");
        var preparedAlphamaps = preparedData != null ? Get(preparedData, "lastAlphamaps") as float[,,] : null;
        const int expectedPreloadAlphamapResolution = 128;
        bool preloadReadyBeforeReveal = preparedObject != null && !preparedObject.activeSelf &&
            preparedData != null && (bool)Get(preparedData, "heightmapSynchronized") &&
            preparedAlphamaps != null &&
            preparedAlphamaps.GetLength(0) == expectedPreloadAlphamapResolution &&
            preparedAlphamaps.GetLength(1) == expectedPreloadAlphamapResolution;

        target.transform.position = new Vector3(104f, 60f, 40f);
        bool movedAndSettled = Settle(900);
        var movedActive = (IDictionary)Get(Get(terrain, "chunkRegistry"), "active");
        bool preparedTileReusedOnReveal = movedActive.Contains(new Unity.Mathematics.int2(6, 0)) &&
            ReferenceEquals(movedActive[new Unity.Mathematics.int2(6, 0)], preparedChunk) &&
            preparedObject != null && preparedObject.activeSelf;
        Check("the one-chunk preload ring reveals a prepared tile without rebuilding its TerrainData",
            movedAndSettled && preloadReadyBeforeReveal && preparedTileReusedOnReveal,
            "was prepared while hidden, then reused at the visible radius boundary");
        int allocationsAfterMove = Unity.Collections.NativeArray<float>.TotalAllocations;
        Check("Terrain staging buffers are reused while streaming to a new chunk origin",
            movedAndSettled && pooledTerrainBuffers > 0 &&
            allocationsAfterMove == allocationsAfterInitialStream,
            "pool before move=" + pooledTerrainBuffers +
            " height buffer allocations before=" + allocationsAfterInitialStream +
            " after=" + allocationsAfterMove);

        target.transform.position = new Vector3(40f, 60f, 40f);
        Settle(900);

        var active = (IDictionary)Get(Get(terrain, "chunkRegistry"), "active");
        int expectedVisibleTiles = 0;
        int expectedPreloadTiles = 0;
        int maximumRetainedTiles = 0;
        int visibleRadius = terrain.EffectiveViewRadius;
        int preloadRadius = terrain.EffectivePreloadRadius;
        int retainRadius = preloadRadius + terrain.unloadMargin;
        for (int z = -retainRadius; z <= retainRadius; z++)
            for (int x = -retainRadius; x <= retainRadius; x++)
            {
                int distanceSquared = x * x + z * z;
                if (distanceSquared <= visibleRadius * visibleRadius) expectedVisibleTiles++;
                if (distanceSquared <= preloadRadius * preloadRadius) expectedPreloadTiles++;
                if (distanceSquared <= retainRadius * retainRadius) maximumRetainedTiles++;
            }

        int tileCount = 0, heightmaps = 0, alphamaps = 0, fiveLayerMaps = 0;
        int completeAlphamapBatchSets = 0;
        const int expectedAlphamapResolution = 128;
        const int expectedBaseMapResolution = 128;
        float expectedBaseMapDistance = terrain.chunkSize * 3f;
        int baseMapConfiguredTiles = 0, alignedTextureTiles = 0;
        int synchronizedHeightmaps = 0, delayedHeightmapUploads = 0;
        int visibleChunks = 0, visibleSynchronizedChunks = 0, hiddenPreparedChunks = 0;
        int nearLodTiles = 0, farLodTiles = 0, configuredVisibleRenderTiles = 0;
        float worstWeightSum = 0f;
        foreach (DictionaryEntry entry in active)
        {
            tileCount++;
            int cx = (int)Get(entry.Key, "x");
            int cz = (int)Get(entry.Key, "y");
            bool distant = cx * cx + cz * cz > 9;
            float expectedPixelError = (float)Call("GetTerrainPixelError",
                new Unity.Mathematics.int2(cx, cz), new Unity.Mathematics.int2(0, 0));
            var terrainComponent = Get(entry.Value, "terrain") as Terrain;
            var chunkObject = Get(entry.Value, "go") as GameObject;
            bool isVisible = chunkObject != null && chunkObject.activeSelf;
            if (isVisible)
            {
                if (distant) farLodTiles++;
                else nearLodTiles++;

                if (terrainComponent != null &&
                    Math.Abs(terrainComponent.heightmapPixelError - expectedPixelError) < 1e-4f &&
                    terrainComponent.heightmapMaximumLOD == 0 &&
                    Math.Abs(terrainComponent.basemapDistance - expectedBaseMapDistance) < 1e-4f &&
                    terrainComponent.drawInstanced)
                    configuredVisibleRenderTiles++;
            }
            var data = Get(entry.Value, "terrainData") as TerrainData;
            if (data == null) continue;
            if (data.baseMapResolution == expectedBaseMapResolution) baseMapConfiguredTiles++;
            bool tilePeriodsAligned = data.terrainLayers != null && data.terrainLayers.Length > 0;
            if (tilePeriodsAligned)
            {
                for (int layer = 0; layer < data.terrainLayers.Length; layer++)
                {
                    float tileX = data.terrainLayers[layer].tileSize.x;
                    float tileZ = data.terrainLayers[layer].tileSize.y;
                    if (tileX <= 0f || tileZ <= 0f ||
                        Math.Abs(data.size.x / tileX - Math.Round(data.size.x / tileX)) > 1e-4f ||
                        Math.Abs(data.size.z / tileZ - Math.Round(data.size.z / tileZ)) > 1e-4f)
                    {
                        tilePeriodsAligned = false;
                        break;
                    }
                }
            }
            if (tilePeriodsAligned) alignedTextureTiles++;
            if (data.lastHeights != null && data.lastHeights.GetLength(0) == 65) heightmaps++;
            if (data.usedDelayedSetHeights) delayedHeightmapUploads++;
            if (data.heightmapSynchronized) synchronizedHeightmaps++;
            if (isVisible)
            {
                visibleChunks++;
                if (data.heightmapSynchronized) visibleSynchronizedChunks++;
            }
            else if (data.heightmapSynchronized)
            {
                hiddenPreparedChunks++;
            }
            if (data.lastAlphamaps == null) continue;
            alphamaps++;
            if (data.alphamapResolution == expectedAlphamapResolution &&
                data.lastAlphamaps.GetLength(0) == expectedAlphamapResolution &&
                data.lastAlphamaps.GetLength(1) == expectedAlphamapResolution &&
                data.alphamapLayers == TerrainColor.LayerCount && data.lastAlphamaps.GetLength(2) == TerrainColor.LayerCount)
                fiveLayerMaps++;
            if (data.alphamapUploadCalls >= 4 &&
                data.alphamapUploadCalls % 4 == 0 &&
                data.alphamapRowsUploaded == data.alphamapUploadCalls * 32 &&
                data.alphamapRowsUploaded % expectedAlphamapResolution == 0)
                completeAlphamapBatchSets++;
            int alphaStep = Math.Max(1, expectedAlphamapResolution / 7);
            for (int z = 0; z < expectedAlphamapResolution; z += alphaStep)
                for (int x = 0; x < expectedAlphamapResolution; x += alphaStep)
                {
                    float sum = 0f;
                    for (int layer = 0; layer < TerrainColor.LayerCount; layer++)
                        sum += data.lastAlphamaps[z, x, layer];
                    worstWeightSum = Math.Max(worstWeightSum, Math.Abs(sum - 1f));
                }
        }

        Check("terrain streaming retains the fully prepared preload ring",
            tileCount >= expectedPreloadTiles && tileCount <= maximumRetainedTiles,
            "visible=" + expectedVisibleTiles + " preload=" + expectedPreloadTiles +
            " retained limit=" + maximumRetainedTiles + " actual=" + tileCount);
        Check("only the requested visible radius is rendered",
            visibleChunks == expectedVisibleTiles,
            "visible=" + visibleChunks + " expected=" + expectedVisibleTiles);
        Check("hidden preload chunks have completed heightmap and alphamap synchronization",
            hiddenPreparedChunks >= expectedPreloadTiles - expectedVisibleTiles,
            "prepared hidden=" + hiddenPreparedChunks +
            " minimum=" + (expectedPreloadTiles - expectedVisibleTiles));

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
        Check("every resident visible or preloaded tile receives a 65x65 heightmap",
            tileCount > 0 && heightmaps == tileCount, "resident=" + tileCount + " heightmaps=" + heightmaps);
        Check("every resident heightmap uses delayed upload and completes LOD synchronization",
            synchronizedHeightmaps == tileCount && delayedHeightmapUploads == tileCount,
            "resident=" + tileCount + " delayed uploads=" + delayedHeightmapUploads +
            " synchronized=" + synchronizedHeightmaps);
        Check("every visible Terrain chunk is synchronized before activation",
            visibleSynchronizedChunks == expectedVisibleTiles,
            "visible and synchronized=" + visibleSynchronizedChunks + "/" + expectedVisibleTiles);
        Check("every resident tile receives the PC alphamap resolution and exactly five layers",
            alphamaps == tileCount && fiveLayerMaps == tileCount,
            "resident=" + tileCount + " expected resolution=" + expectedAlphamapResolution +
            " alphamaps=" + alphamaps + " five-layer maps=" + fiveLayerMaps);
        Check("every resident alphamap is uploaded as complete 32-row batches",
            completeAlphamapBatchSets == tileCount,
            "resident=" + tileCount + " complete batch sets=" + completeAlphamapBatchSets);
        Check("every resident Terrain chunk uses the platform-appropriate distant base map resolution",
            baseMapConfiguredTiles == tileCount,
            "resident=" + tileCount + " expected base-map resolution=" + expectedBaseMapResolution +
            " configured=" + baseMapConfiguredTiles);
        Check("Every resident Terrain texture repeat is phase-aligned to its chunk size",
            alignedTextureTiles == tileCount,
            "resident=" + tileCount + " phase-aligned texture sets=" + alignedTextureTiles);
        Check("Terrain alphamap weights are normalized",
            worstWeightSum < 1e-4f, "worst |sum-1|=" + worstWeightSum);
        Check("near and far Terrain use the smooth distance-based LOD policy",
            nearLodTiles > 0 && farLodTiles > 0 &&
            configuredVisibleRenderTiles == visibleChunks,
            "resident=" + tileCount + " visible=" + visibleChunks +
            " near visible=" + nearLodTiles + " far visible=" + farLodTiles +
            " correctly configured visible=" + configuredVisibleRenderTiles);

        terrain.viewRadius = 22;
        Check("Terrain visible and preload radii respect the explicit safety cap",
            terrain.EffectiveViewRadius == terrain.terrainViewRadiusLimit && terrain.viewRadius == 22 &&
            terrain.EffectivePreloadRadius == terrain.terrainViewRadiusLimit + terrain.terrainPreloadMargin,
            "visible=" + terrain.EffectiveViewRadius + " preload=" + terrain.EffectivePreloadRadius +
            " margin=" + terrain.terrainPreloadMargin);

        TreeRepresentationHysteresisTest();
        TreeRepresentationRefreshQueueTest();

        int pooledBeforeShutdown = Count(Get(terrain, "terrainBufferPool"));
        Call("OnDisable");
        Check("shutdown completes and releases pending generation jobs",
            Pending() == 0, "pending jobs=" + Pending());
        Check("shutdown releases every pooled Terrain staging buffer",
            Count(Get(terrain, "terrainBufferPool")) == 0,
            "pooled before shutdown=" + pooledBeforeShutdown);

        // A mismatched felled-ID capacity must not evict a compatible buffer deeper in the pool.
        terrain.maxJobsInFlight = 10;
        terrain.maxTotalJobsInFlight = 9;
        var reusable = new PropBuffers(96, 8, 1);
        var mismatched = new PropBuffers(96, 8, 2);
        Call("ReturnPropBuffers", reusable);
        Call("ReturnPropBuffers", mismatched);

        var rented = (PropBuffers)Call("RentPropBuffers", 96, 8, 1);
        Check("Props buffer pool finds matching felled-ID capacity below a mismatched entry",
            ReferenceEquals(rented, reusable) && Count(Get(terrain, "propBufferPool")) == 1,
            "reused 96/8/1 buffer; retained 96/8/2 buffer");
        Call("ReturnPropBuffers", rented);

        int propsPoolLimit = Math.Min(terrain.maxTotalJobsInFlight, Math.Max(1, terrain.maxJobsInFlight / 2));
        for (int i = 0; i < 6; i++)
            Call("ReturnPropBuffers", new PropBuffers(300 + i, 8, 1));
        int propsPoolCount = Count(Get(terrain, "propBufferPool"));
        Check("Props buffer pool respects the props job concurrency ceiling",
            propsPoolCount <= propsPoolLimit,
            "pooled=" + propsPoolCount + " limit=" + propsPoolLimit);

        var propsPool = (IList)Get(terrain, "propBufferPool");
        for (int i = 0; i < propsPool.Count; i++)
            ((PropBuffers)propsPool[i]).Dispose();
        propsPool.Clear();

        TerrainCompletionFailureRecoveryTest();
        TerrainStagingFailureAndClearTests();
        PropsCompletionFailureRecoveryTest();
    }

    public static void Main()
    {
        Check("Harness resolves the packaged KAVS desktop water material",
            Resources.Load<Material>("KAVS_Water_Desktop") != null,
            "matches Assets/Game/World/Water/Resources/KAVS_Water_Desktop.mat");

        TerrainChunkRegistryTest();
        TerrainMaterialMappingTest();
        TerrainStreamingTest();
        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }
}
