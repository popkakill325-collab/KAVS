using System;
using System.Collections;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;
using LowPolyLand;

public static class Program
{
    static InfiniteLowPolyTerrain T;
    static int fails;
    const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    static void Check(string name, bool ok, string info)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info);
        if (!ok) fails++;
    }

    static object Get(object o, string n)
    {
        var f = o.GetType().GetField(n, BF);
        if (f == null) throw new Exception("no field " + n);
        return f.GetValue(o);
    }

    static void Set(object o, string n, object v)
    {
        var f = o.GetType().GetField(n, BF);
        if (f == null) throw new Exception("no field " + n);
        f.SetValue(o, v);
    }

    static object Call(string m, params object[] a)
    {
        var mi = typeof(InfiniteLowPolyTerrain).GetMethod(m, BF);
        if (mi == null) throw new Exception("no method " + m);
        return mi.Invoke(T, a);
    }

    static int Count(object o)
    {
        return (int)o.GetType().GetProperty("Count").GetValue(o);
    }

    static void SetMembership(string field, string method, int2 coord)
    {
        object collection = Get(T, field);
        collection.GetType().GetMethod(method).Invoke(collection, new object[] { coord });
    }

    static bool HasCoord(string field, int2 coord)
    {
        object collection = Get(T, field);
        return (bool)collection.GetType().GetMethod("Contains").Invoke(collection, new object[] { coord });
    }

    static void Frames(int n)
    {
        for (int i = 0; i < n; i++)
        {
            Time.unscaledTime += 0.05f;
            Call("LateUpdate");
        }
    }

    static int Pending()
    {
        return Count(Get(T, "pending")) + Count(Get(T, "propPending"));
    }

    static bool Settle(int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            Frames(1);
            bool noWork = Pending() == 0;
            int relodLeft = (int)Get(T, "relodHead") < Count(Get(T, "relodQueue")) ? 1 : 0;
            int queueLeft = (int)Get(T, "queueHead") < Count(Get(T, "queue")) ? 1 : 0;
            int propsLeft = (int)Get(T, "propQueueHead") < Count(Get(T, "propQueue")) ? 1 : 0;
            if (noWork && relodLeft == 0 && queueLeft == 0 &&
                Count(Get(T, "stitchCheck")) == 0 && propsLeft == 0)
            {
                Frames(6);
                if (Pending() == 0) return true;
            }
        }
        return false;
    }

    static void Verify(string phase)
    {
        var active = (IDictionary)Get(T, "active");
        int chunksNeedingRelod = 0;
        int2 center = (int2)Get(T, "lastCenter");
        foreach (DictionaryEntry entry in active)
        {
            if ((bool)Call("NeedsRelod", entry.Value, center))
                chunksNeedingRelod++;
        }

        Check(phase + ": LOD and stitching converged",
            chunksNeedingRelod == 0,
            "active chunks=" + active.Count + " needing rebuild=" + chunksNeedingRelod);
    }

    static void TerrainModeTest()
    {
        var go = new GameObject("TerrainWorld");
        T = go.AddComponent<InfiniteLowPolyTerrain>();
        var target = new GameObject("TerrainPlayer");
        target.transform.position = new Vector3(40f, 60f, 40f);
        T.target = target.transform;
        T.useUnityTerrain = true;
        T.viewRadius = 3;
        T.unloadMargin = 1;
        T.immediateRadius = 1;
        T.treeRadius = 1;
        T.maxJobsInFlight = 6;
        T.maxMeshesPerFrame = 4;

        Call("OnEnable");
        bool settled = Settle(700);
        Check("Terrain mode: world settles", settled, "pending jobs=" + Pending());

        var active = (IDictionary)Get(T, "active");
        int tiles = 0, withHeights = 0, withAlpha = 0, layerCountOk = 0;
        float worstSum = 0f;
        foreach (DictionaryEntry entry in active)
        {
            tiles++;
            var data = Get(entry.Value, "terrainData") as TerrainData;
            if (data == null) continue;
            if (data.lastHeights != null && data.lastHeights.GetLength(0) == 65) withHeights++;
            if (data.lastAlphamaps == null) continue;
            withAlpha++;
            if (data.alphamapLayers == 8 && data.lastAlphamaps.GetLength(2) == 8) layerCountOk++;
            for (int z = 0; z < 64; z += 9)
                for (int x = 0; x < 64; x += 7)
                {
                    float sum = 0f;
                    for (int l = 0; l < 8; l++) sum += data.lastAlphamaps[z, x, l];
                    worstSum = Math.Max(worstSum, Math.Abs(sum - 1f));
                }
        }
        Check("Terrain mode: every tile gets a 65x65 heightmap", tiles > 0 && withHeights == tiles,
            "tiles=" + tiles + " with heights=" + withHeights);
        Check("Terrain mode: every tile gets a palette alphamap with 8 layers",
            withAlpha == tiles && layerCountOk == tiles, "tiles=" + tiles + " alphamaps=" + withAlpha);
        Check("Terrain mode: alphamap weights sum to 1", worstSum < 1e-4f, "worst |sum-1|=" + worstSum);

        T.viewRadius = 22;
        Check("Terrain mode: view radius is capped by terrainViewRadiusLimit",
            T.EffectiveViewRadius == T.terrainViewRadiusLimit && T.viewRadius == 22,
            "effective=" + T.EffectiveViewRadius + " limit=" + T.terrainViewRadiusLimit);

        Call("OnDisable");
        Check("Terrain mode: shutdown leaves no pending jobs", Pending() == 0, "pending=" + Pending());
    }

    public static void Main()
    {
        TerrainModeTest();

        // The remaining checks cover the mesh/LOD renderer, which is the fallback mode now.
        var go = new GameObject("World");
        T = go.AddComponent<InfiniteLowPolyTerrain>();
        T.useUnityTerrain = false;
        var target = new GameObject("Player");
        target.transform.position = new Vector3(40f, 60f, 40f);
        T.target = target.transform;
        T.viewRadius = 6;
        T.unloadMargin = 1;
        T.lodRadius0 = 1.5f;
        T.lodRadius1 = 3f;
        T.lodRadius2 = 4.5f;
        T.lodRadius3 = 5.5f;
        T.immediateRadius = 1;
        T.treeRadius = 1;
        T.maxJobsInFlight = 6;
        T.maxMeshesPerFrame = 4;

        Call("OnEnable");
        bool settled = Settle(700);
        Check("initial world settles", settled, "pending jobs=" + Pending());
        if (!settled)
        {
            Console.WriteLine("FAILED: " + fails);
            Environment.Exit(1);
            return;
        }

        Vector3 originalTerrainPosition = T.transform.position;
        T.transform.position = new Vector3(17f, 1f, -10f);
        NoiseParams terrainNoise = (NoiseParams)Get(T, "noiseParams");
        float expectedWorldHeight = WorldField.Height(40f, 50f, terrainNoise) + 1f;
        float actualWorldHeight = T.SampleHeight(57f, 40f);
        Check("world height queries use the terrain's local grid origin",
            Math.Abs(actualWorldHeight - expectedWorldHeight) < 1e-4f,
            "expected=" + expectedWorldHeight.ToString("0.0000") +
            " actual=" + actualWorldHeight.ToString("0.0000"));
        T.transform.position = originalTerrainPosition;

        Verify("start");

        var active = (IDictionary)Get(T, "active");
        int coreLod0 = 0;
        int outerLod4 = 0;
        foreach (DictionaryEntry entry in active)
        {
            int lod = (int)Get(entry.Value, "lod");
            if (lod == 0) coreLod0++;
            if (lod == 4) outerLod4++;
        }
        Check("central LOD0 area is exactly nine chunks (3x3)", coreLod0 == 9,
            "LOD0 chunks=" + coreLod0);
        Check("outer view ring uses LOD4", outerLod4 > 0,
            "LOD4 chunks=" + outerLod4);

        // A newly scheduled chunk must not be accepted after the target has moved away.
        int2 initialCenter = (int2)Call("WorldToChunk", target.transform.position);
        int2 staleInitialCoord = initialCenter + new int2(2, 0);
        Call("Recycle", staleInitialCoord);
        int staleInitialLod = (int)Call("DesiredLod", staleInitialCoord, initialCenter, -1);
        int staleInitialStitch = (int)Call("StitchFor", staleInitialCoord, staleInitialLod);
        object staleInitialJob = Call("Schedule", staleInitialCoord, staleInitialLod, staleInitialStitch, false, 0);
        SetMembership("pendingSet", "Add", staleInitialCoord);

        target.transform.position += new Vector3(6f * T.chunkSize, 0f, 0f);
        int2 movedCenter = (int2)Call("WorldToChunk", target.transform.position);
        Set(T, "lastCenter", movedCenter);
        Call("RefreshWanted", movedCenter);
        SetMembership("pendingSet", "Remove", staleInitialCoord);
        Call("Finish", staleInitialJob);

        active = (IDictionary)Get(T, "active");
        Check("stale initial LOD result is discarded", !active.Contains(staleInitialCoord),
            "old LOD=" + staleInitialLod + " current desired=" +
            Call("DesiredLod", staleInitialCoord, movedCenter, -1));
        Check("stale initial chunk is requeued", HasCoord("queue", staleInitialCoord),
            "coord=" + staleInitialCoord);

        settled = Settle(1200);
        Check("world settles after stale initial job", settled, "");
        active = (IDictionary)Get(T, "active");
        int expectedInitialLod = (int)Call("DesiredLod", staleInitialCoord, movedCenter, -1);
        Check("initial chunk is rebuilt at current LOD",
            active.Contains(staleInitialCoord) &&
            (int)Get(active[staleInitialCoord], "lod") == expectedInitialLod,
            "expected LOD=" + expectedInitialLod + " actual=" +
            (active.Contains(staleInitialCoord) ? Get(active[staleInitialCoord], "lod") : "missing"));

        // A relod job started near the player must not overwrite a chunk after the player leaves.
        int2 staleRelodCoord = movedCenter + new int2(4, 0);
        active = (IDictionary)Get(T, "active");
        Check("relod race test precondition: far chunk is active",
            active.Contains(staleRelodCoord), "coord=" + staleRelodCoord);
        Vector3 targetAtRelod = target.transform.position + new Vector3(4f * T.chunkSize, 0f, 0f);
        target.transform.position = targetAtRelod;
        int2 relodCenter = (int2)Call("WorldToChunk", target.transform.position);
        Set(T, "lastCenter", relodCenter);
        Call("RefreshWanted", relodCenter);

        active = (IDictionary)Get(T, "active");
        object relodChunk = active[staleRelodCoord];
        int previousRelodLod = (int)Get(relodChunk, "lod");
        int nearRelodLod = (int)Call("DesiredLod", staleRelodCoord, relodCenter, previousRelodLod);
        int nearRelodStitch = (int)Call("StitchFor", staleRelodCoord, nearRelodLod);
        int relodVersion = (int)Get(relodChunk, "version");
        object staleRelodJob = Call("Schedule", staleRelodCoord, nearRelodLod, nearRelodStitch, true, relodVersion);
        SetMembership("relodSet", "Add", staleRelodCoord);

        target.transform.position = targetAtRelod + new Vector3(6f * T.chunkSize, 0f, 0f);
        int2 awayCenter = (int2)Call("WorldToChunk", target.transform.position);
        Set(T, "lastCenter", awayCenter);
        Call("RefreshWanted", awayCenter);
        SetMembership("relodSet", "Remove", staleRelodCoord);
        Call("Finish", staleRelodJob);

        active = (IDictionary)Get(T, "active");
        Check("stale relod result cannot overwrite the active chunk",
            active.Contains(staleRelodCoord) &&
            (int)Get(active[staleRelodCoord], "lod") == previousRelodLod,
            "kept LOD=" + previousRelodLod + " current desired=" +
            Call("DesiredLod", staleRelodCoord, awayCenter, previousRelodLod));

        settled = Settle(1200);
        Check("world settles after stale relod job", settled, "");
        active = (IDictionary)Get(T, "active");
        int expectedRelodLod = (int)Call("DesiredLod", staleRelodCoord, awayCenter,
            active.Contains(staleRelodCoord) ? (int)Get(active[staleRelodCoord], "lod") : -1);
        Check("stale relod is rebuilt at current LOD",
            active.Contains(staleRelodCoord) &&
            (int)Get(active[staleRelodCoord], "lod") == expectedRelodLod &&
            !(bool)Call("NeedsRelod", active[staleRelodCoord], awayCenter),
            "expected LOD=" + expectedRelodLod + " actual=" +
            (active.Contains(staleRelodCoord) ? Get(active[staleRelodCoord], "lod") : "missing"));

        Verify("after stale LOD jobs");

        target.transform.position += new Vector3(330f, 0f, 120f);
        settled = Settle(900);
        Check("world settles after moving 350 m", settled, "");
        Verify("moved");

        // View distance must be honored without overwriting the independent LOD presets.
        T.lodRadius0 = 2.2f;
        T.lodRadius1 = 5.5f;
        T.lodRadius2 = 9.5f;
        T.lodRadius3 = 16.5f;
        foreach (int radius in new[] { 2, 4 })
        {
            T.viewRadius = radius;
            T.Rebuild();
            settled = Settle(1200);
            Check("view distance " + radius + " is honored",
                settled && T.viewRadius == radius && T.lodRadius2 == 9.5f,
                "viewRadius=" + T.viewRadius + " lodRadius2=" + T.lodRadius2 +
                " chunks=" + T.ActiveChunks);
        }

        // A fresh load should not need a second build pass after neighbour discovery.
        T.viewRadius = 12;
        T.Rebuild();
        int relodsRequested = 0;
        for (int frame = 0; frame < 1200; frame++)
        {
            Frames(1);
            relodsRequested = Math.Max(relodsRequested, Count(Get(T, "relodQueue")) -
                (int)Get(T, "relodHead"));
        }
        Check("fresh load needs no second build pass", relodsRequested == 0,
            "queued relods=" + relodsRequested);
        Verify("after fresh load");

        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }
}