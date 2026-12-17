using System.Collections.Generic;
using System;
using System.Collections;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;
using LowPolyLand;

public static class Program
{
    static InfiniteLowPolyTerrain T;
    static int fails = 0;
    static int prematureVolumeActivations;
    static int renderableVolumeBlocksBeforeSwap;
    static int partialMultiBlockFrames;
    const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    static void Check(string name, bool ok, string info) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info); if (!ok) fails++; }
    static object Get(object o, string n) { var f = o.GetType().GetField(n, BF); if (f == null) throw new Exception("no field " + n); return f.GetValue(o); }
    static void Set(object o, string n, object v) { o.GetType().GetField(n, BF).SetValue(o, v); }
    static object Call(string m, params object[] a) { var mi = typeof(InfiniteLowPolyTerrain).GetMethod(m, BF); if (mi == null) throw new Exception("no method " + m); return mi.Invoke(T, a); }

    static int Cnt(object o) { return (int)o.GetType().GetProperty("Count").GetValue(o); }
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
            ObserveVolumeHandoff();
        }
    }

    static void ObserveVolumeHandoff()
    {
        var chunks = (IDictionary)Get(T, "active");
        var volumes = (IDictionary)Get(T, "volActive");
        foreach (DictionaryEntry entry in chunks)
        {
            object ch = entry.Value;
            if (!(bool)Get(ch, "vol") || (bool)Get(ch, "volHidden")) continue;

            var coords = (IList)Get(ch, "volCoords");
            if (coords == null) continue;
            int ready = 0;
            for (int i = 0; i < coords.Count; i++)
            {
                int3 coord = (int3)coords[i];
                if (!volumes.Contains(coord)) continue;
                object vc = volumes[coord];
                if ((bool)Get(vc, "ready")) ready++;

                if ((int)Get(vc, "verts") > 0)
                {
                    renderableVolumeBlocksBeforeSwap++;
                    var go = (GameObject)Get(vc, "go");
                    if (go != null && go.activeSelf) prematureVolumeActivations++;
                }
            }

            if (coords.Count > 1 && ready > 0 && ready < coords.Count)
                partialMultiBlockFrames++;
        }
    }

    static int Pending()
    {
        return Cnt(Get(T, "pending")) + Cnt(Get(T, "volPending")) + Cnt(Get(T, "propPending"));
    }

    static bool Settle(int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            Frames(1);
            bool noWork = Pending() == 0;
            int relodLeft = (int)Get(T, "relodHead") < Cnt(Get(T, "relodQueue")) ? 1 : 0;
            int qLeft = (int)Get(T, "queueHead") < Cnt(Get(T, "queue")) ? 1 : 0;
            int vq = (int)Get(T, "volQueueHead") < Cnt(Get(T, "volQueue")) ? 1 : 0;
            int vu = Cnt(Get(T, "volUrgent"));
            if (noWork && relodLeft == 0 && qLeft == 0 && vq == 0 && vu == 0 && Cnt(Get(T, "stitchCheck")) == 0 && Cnt(Get(T, "propQueue")) <= (int)Get(T, "propQueueHead"))
            {
                // дать отработать коллайдерам и отложенным проверкам ещё пару кадров
                Frames(6);
                if (Pending() == 0) return true;
            }
        }
        return false;
    }

    static void TestVolumeHandoff()
    {
        var active = (IDictionary)Get(T, "active");
        NoiseParams noise = (NoiseParams)Get(T, "noiseParams");
        object probeChunk = null;
        float probeHeight = 0f;
        int2 probeCoord = default;

        foreach (DictionaryEntry entry in active)
        {
            object candidate = entry.Value;
            if ((int)Get(candidate, "lod") != 0) continue;
            int2 coord = (int2)entry.Key;
            float x = coord.x * T.chunkSize + T.chunkSize * 0.5f;
            float z = coord.y * T.chunkSize + T.chunkSize * 0.5f;
            float h = WorldField.Height(x, z, noise);
            if (h <= InfiniteLowPolyTerrain.VolYMin + BuildVolumeJob.SizeY) continue;
            probeChunk = candidate;
            probeHeight = h;
            probeCoord = coord;
            break;
        }

        if (probeChunk == null)
        {
            Check("handoff regression test found a surface above the volume floor", false,
                "no active LOD0 chunk has a sample above " + (InfiniteLowPolyTerrain.VolYMin + BuildVolumeJob.SizeY) + " m");
            return;
        }

        float oldMinY = (float)Get(probeChunk, "minY");
        float oldMaxY = (float)Get(probeChunk, "maxY");
        int oldJobs = T.maxJobsInFlight;
        int oldTotalJobs = T.maxTotalJobsInFlight;
        Vector3 oldTarget = T.target.position;

        // Force several vertical slices around a known surface point. Sorting from above
        // guarantees that the surface-bearing slice completes before a lower solid slice.
        Call("DisableVolume", probeChunk);
        Set(probeChunk, "minY", InfiniteLowPolyTerrain.VolYMin);
        Set(probeChunk, "maxY", probeHeight + 96f);

        Vector3 stagedTarget = oldTarget;
        float localX = probeCoord.x * T.chunkSize + T.chunkSize * 0.5f;
        float localZ = probeCoord.y * T.chunkSize + T.chunkSize * 0.5f;
        stagedTarget.y = T.transform.TransformPoint(new Vector3(localX, probeHeight + 256f, localZ)).y;
        T.target.position = stagedTarget;
        T.maxJobsInFlight = 1;
        T.maxTotalJobsInFlight = 1;
        prematureVolumeActivations = 0;
        renderableVolumeBlocksBeforeSwap = 0;
        partialMultiBlockFrames = 0;

        Call("EnableVolume", probeChunk);
        Call("RefreshVolume", (int2)Get(T, "lastCenter"));
        bool stagedSettled = Settle(500);
        Check("handoff regression test settles the staged multi-slice chunk", stagedSettled,
            "chunk=" + probeCoord + " partial multi-block frames=" + partialMultiBlockFrames);
        Check("handoff regression test exercised an incomplete multi-block state",
            partialMultiBlockFrames > 0, "partial frames=" + partialMultiBlockFrames);
        Check("handoff regression test built a non-empty surface volume block",
            renderableVolumeBlocksBeforeSwap > 0, "non-empty block observations=" + renderableVolumeBlocksBeforeSwap);
        Check("volume blocks remain hidden until the parent surface is swapped",
            prematureVolumeActivations == 0, "premature visible block-frames=" + prematureVolumeActivations);

        // Restore the exact generated bounds, target and scheduling limits before the rest of the tests.
        Call("DisableVolume", probeChunk);
        Set(probeChunk, "minY", oldMinY);
        Set(probeChunk, "maxY", oldMaxY);
        T.target.position = oldTarget;
        T.maxJobsInFlight = oldJobs;
        T.maxTotalJobsInFlight = oldTotalJobs;
        Call("EnableVolume", probeChunk);
        Call("RefreshVolume", (int2)Get(T, "lastCenter"));
        bool restored = Settle(1200);
        Check("normal volume range is restored after the handoff regression test", restored,
            "chunk=" + probeCoord);
    }

    static bool HasVisibleVolumeBlock(IDictionary volumes, int3 coord)
    {
        if (!volumes.Contains(coord)) return false;
        object vc = volumes[coord];
        return (bool)Get(vc, "ready") && (int)Get(vc, "verts") > 0 &&
               (bool)Get(Get(vc, "hf"), "volHidden");
    }

    static void Verify(string phase)
    {
        var active = (IDictionary)Get(T, "active");
        int center = 0, bad = 0, badStitch = 0, volMissing = 0, volOnFar = 0, notHidden = 0, colNotReleased = 0, lod0 = 0;
        int2 lc = (int2)Get(T, "lastCenter");
        foreach (DictionaryEntry kv in active)
        {
            var ch = kv.Value;
            int lod = (int)Get(ch, "lod");
            bool vol = (bool)Get(ch, "vol");
            bool needs = (bool)Call("NeedsRelod", ch, lc);
            if (needs) badStitch++;
            if (lod == 0) { lod0++; if (!vol) volMissing++; else { if (!(bool)Get(ch, "volHidden")) notHidden++; if (!(bool)Get(ch, "hfColReleased")) colNotReleased++; } }
            else if (vol) volOnFar++;
        }
        Check(phase + ": LOD and stitching converged (no chunk wants a rebuild)", badStitch == 0, "chunks=" + active.Count + " needing relod=" + badStitch);
        Check(phase + ": every LOD0 chunk has the unified 3D volume, far chunks do not", volMissing == 0 && volOnFar == 0, "lod0=" + lod0 + " missing=" + volMissing + " volumeOnFar=" + volOnFar);
        Check(phase + ": surface hidden only after volume ready (all LOD0 chunks swapped)", notHidden == 0, "not swapped=" + notHidden);
        Check(phase + ": heightfield collider handed over to volume colliders", colNotReleased == 0, "not released=" + colNotReleased);

        var pendingJobs = (IList)Get(T, "volPending");
        var pendingCoords = new HashSet<int3>();
        int duplicatePending = 0;
        for (int i = 0; i < pendingJobs.Count; i++)
        {
            int3 coord = (int3)Get(pendingJobs[i], "coord");
            if (!pendingCoords.Add(coord)) duplicatePending++;
        }
        Check(phase + ": at most one in-flight job per underground block", duplicatePending == 0,
            "pending=" + pendingJobs.Count + " duplicate blocks=" + duplicatePending);

        var vols = (IDictionary)Get(T, "volActive");
        int notReady = 0, badVolumeVisibility = 0, badVolumeSnapMask = 0;
        foreach (DictionaryEntry kv in vols)
        {
            object vc = kv.Value;
            if (!(bool)Get(vc, "ready")) notReady++;
            object owner = Get(vc, "hf");
            bool shouldBeVisible = (bool)Get(owner, "volHidden") && (int)Get(vc, "verts") > 0;
            bool isVisible = ((GameObject)Get(vc, "go")).activeSelf;
            if (isVisible != shouldBeVisible) badVolumeVisibility++;

            int3 block = (int3)kv.Key;
            int pendingMask = (int)Get(vc, "pendingSnapMask");
            if (pendingMask != -1) badVolumeSnapMask++;
            int expectedMask = 0;
            if (!HasVisibleVolumeBlock(vols, new int3(block.x - 1, block.y, block.z))) expectedMask |= 1;
            if (!HasVisibleVolumeBlock(vols, new int3(block.x + 1, block.y, block.z))) expectedMask |= 2;
            if (!HasVisibleVolumeBlock(vols, new int3(block.x, block.y, block.z - 1))) expectedMask |= 4;
            if (!HasVisibleVolumeBlock(vols, new int3(block.x, block.y, block.z + 1))) expectedMask |= 8;
            int builtMask = (int)Get(vc, "meshSnapMask");
            int liveMask = (int)Call("SnapMaskFor", block);
            if (builtMask != expectedMask || liveMask != expectedMask) badVolumeSnapMask++;
        }
        Check(phase + ": all active underground segments are ready (no skirt rebuild pass)", notReady == 0, "blocks=" + vols.Count + " notReady=" + notReady);
        Check(phase + ": volume visibility matches the parent chunk handoff", badVolumeVisibility == 0,
            "blocks with incorrect visibility=" + badVolumeVisibility);
        Check(phase + ": only faces against a heightfield are projected; visible volume seams stay unsnapped",
            badVolumeSnapMask == 0, "blocks with stale or excessive snap masks=" + badVolumeSnapMask);

        // колонки: каждый подземный блок лежит в активном чанке с включённым объёмом
        int orphan = 0;
        foreach (DictionaryEntry kv in vols)
        {
            int3 c = (int3)kv.Key;
            int2 cc = (int2)Call("ChunkOfBlock", c);
            if (!active.Contains(cc) || !(bool)Get(active[cc], "vol")) orphan++;
        }
        Check(phase + ": no orphan underground blocks", orphan == 0, "orphans=" + orphan);
    }

    public static void Main()
    {
        var go = new GameObject("World");
        T = go.AddComponent<InfiniteLowPolyTerrain>();
        var tgt = new GameObject("Player");
        tgt.transform.position = new Vector3(40f, 60f, 40f);
        T.target = tgt.transform;
        T.viewRadius = 6; T.unloadMargin = 1;
        T.lodRadius0 = 1.5f; T.lodRadius1 = 3f; T.lodRadius2 = 4.5f; T.lodRadius3 = 5.5f;
        T.immediateRadius = 1; T.treeRadius = 1; T.maxJobsInFlight = 6; T.maxMeshesPerFrame = 4;
        Call("OnEnable");
        bool ok = Settle(700);
        Check("initial world settles", ok, "frames ok");
        TestVolumeHandoff();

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

        var startActive = (IDictionary)Get(T, "active");
        int coreLod0 = 0, outerLod4 = 0;
        foreach (DictionaryEntry kv in startActive)
        {
            int lod = (int)Get(kv.Value, "lod");
            if (lod == 0) coreLod0++;
            if (lod == 4) outerLod4++;
        }
        Check("central LOD0 area is exactly nine chunks (3x3)", coreLod0 == 9, "LOD0 chunks=" + coreLod0);
        Check("outer view ring uses LOD4", outerLod4 > 0, "LOD4 chunks=" + outerLod4);

        // Regression: an initial LOD job must not be accepted after the target moves away.
        int2 initialCenter = (int2)Call("WorldToChunk", tgt.transform.position);
        int2 staleInitialCoord = initialCenter + new int2(2, 0);
        Call("Recycle", staleInitialCoord);
        int staleInitialLod = (int)Call("DesiredLod", staleInitialCoord, initialCenter, -1);
        int staleInitialStitch = (int)Call("StitchFor", staleInitialCoord, staleInitialLod);
        object staleInitialJob = Call("Schedule", staleInitialCoord, staleInitialLod, staleInitialStitch, false, 0);
        SetMembership("pendingSet", "Add", staleInitialCoord);

        tgt.transform.position += new Vector3(6f * T.chunkSize, 0f, 0f);
        int2 movedCenter = (int2)Call("WorldToChunk", tgt.transform.position);
        Set(T, "lastCenter", movedCenter);
        Call("RefreshWanted", movedCenter);
        Call("RefreshVolume", movedCenter);
        SetMembership("pendingSet", "Remove", staleInitialCoord);
        Call("Finish", staleInitialJob);

        var active = (IDictionary)Get(T, "active");
        Check("stale initial LOD result is discarded", !active.Contains(staleInitialCoord),
            "old LOD=" + staleInitialLod + " current desired=" + Call("DesiredLod", staleInitialCoord, movedCenter, -1));
        Check("stale initial chunk is requeued", HasCoord("queue", staleInitialCoord), "coord=" + staleInitialCoord);
        ok = Settle(1200);
        Check("world settles after stale initial LOD job", ok, "");
        active = (IDictionary)Get(T, "active");
        int expectedInitialLod = (int)Call("DesiredLod", staleInitialCoord, movedCenter, -1);
        Check("initial chunk is rebuilt at current LOD", active.Contains(staleInitialCoord) &&
            (int)Get(active[staleInitialCoord], "lod") == expectedInitialLod,
            "expected LOD=" + expectedInitialLod + " actual=" + (active.Contains(staleInitialCoord) ? Get(active[staleInitialCoord], "lod") : "missing"));

        // Regression: a relod job started near the player must not overwrite the chunk after the player leaves.
        int2 staleRelodCoord = movedCenter + new int2(4, 0);
        active = (IDictionary)Get(T, "active");
        Check("relod race test precondition: far chunk is active", active.Contains(staleRelodCoord),
            "coord=" + staleRelodCoord);
        Vector3 targetAtRelod = tgt.transform.position + new Vector3(4f * T.chunkSize, 0f, 0f);
        tgt.transform.position = targetAtRelod;
        int2 relodCenter = (int2)Call("WorldToChunk", tgt.transform.position);
        Set(T, "lastCenter", relodCenter);
        Call("RefreshWanted", relodCenter);
        Call("RefreshVolume", relodCenter);

        active = (IDictionary)Get(T, "active");
        object relodChunk = active[staleRelodCoord];
        int previousRelodLod = (int)Get(relodChunk, "lod");
        int nearRelodLod = (int)Call("DesiredLod", staleRelodCoord, relodCenter, previousRelodLod);
        int nearRelodStitch = (int)Call("StitchFor", staleRelodCoord, nearRelodLod);
        int relodVersion = (int)Get(relodChunk, "version");
        object staleRelodJob = Call("Schedule", staleRelodCoord, nearRelodLod, nearRelodStitch, true, relodVersion);
        SetMembership("relodSet", "Add", staleRelodCoord);

        tgt.transform.position = targetAtRelod + new Vector3(6f * T.chunkSize, 0f, 0f);
        int2 awayCenter = (int2)Call("WorldToChunk", tgt.transform.position);
        Set(T, "lastCenter", awayCenter);
        Call("RefreshWanted", awayCenter);
        Call("RefreshVolume", awayCenter);
        SetMembership("relodSet", "Remove", staleRelodCoord);
        Call("Finish", staleRelodJob);

        active = (IDictionary)Get(T, "active");
        Check("stale relod result cannot overwrite the active chunk", active.Contains(staleRelodCoord) &&
            (int)Get(active[staleRelodCoord], "lod") == previousRelodLod,
            "kept LOD=" + previousRelodLod + " current desired=" + Call("DesiredLod", staleRelodCoord, awayCenter, previousRelodLod));
        ok = Settle(1200);
        Check("world settles after stale relod job", ok, "");
        active = (IDictionary)Get(T, "active");
        int expectedRelodLod = (int)Call("DesiredLod", staleRelodCoord, awayCenter,
            active.Contains(staleRelodCoord) ? (int)Get(active[staleRelodCoord], "lod") : -1);
        Check("stale relod is rebuilt at current LOD", active.Contains(staleRelodCoord) &&
            (int)Get(active[staleRelodCoord], "lod") == expectedRelodLod &&
            !(bool)Call("NeedsRelod", active[staleRelodCoord], awayCenter),
            "expected LOD=" + expectedRelodLod + " actual=" + (active.Contains(staleRelodCoord) ? Get(active[staleRelodCoord], "lod") : "missing"));

        Verify("after stale LOD jobs");

        // двигаем игрока ещё на 330 м
        tgt.transform.position += new Vector3(330f, 0f, 120f);
        ok = Settle(900);
        Check("world settles after moving 350 m", ok, "");
        Verify("moved");

        // Копаем прямо через границу двух активных 64-метровых блоков.
        // Игрок остаётся в том же центральном чанке, сосед справа также должен быть LOD 0.
        Vector3 p = tgt.transform.position;
        int2 digCenterChunk = (int2)Call("WorldToChunk", p);
        float seamX = (digCenterChunk.x + 1) * T.chunkSize;
        p.x = seamX - 2f;
        tgt.transform.position = p;
        p = tgt.transform.position;
        float gh = T.SampleHeight(seamX, p.z);
        T.Terraform(new Vector3(seamX, gh - 1f, p.z), 4.5f, false, 6f);
        T.Terraform(new Vector3(seamX, gh - 2f, p.z + 6f), 4.5f, false, 6f);
        bool digSettled = Settle(500);
        Check("excavation across a volume seam settles", digSettled, "pending=" + Pending());

        int wx = Mathf.RoundToInt(seamX);
        int wy = Mathf.RoundToInt(gh - 1f);
        int wz = Mathf.RoundToInt(p.z);
        int3 leftBlock = (int3)Call("OwnerChunk", wx - 1, wy, wz);
        int3 rightBlock = (int3)Call("OwnerChunk", wx, wy, wz);
        var editBlocks = (IDictionary)Get(T, "edits");
        bool haveEditCopies = editBlocks.Contains(leftBlock) && editBlocks.Contains(rightBlock);
        float leftEditValue = 0f, rightEditValue = 0f;
        if (haveEditCopies)
        {
            float[] leftEdit = (float[])editBlocks[leftBlock];
            float[] rightEdit = (float[])editBlocks[rightBlock];
            int leftX = wx - leftBlock.x * BuildVolumeJob.SizeX + 1;
            int rightX = wx - rightBlock.x * BuildVolumeJob.SizeX + 1;
            int leftY = wy - ((int)InfiniteLowPolyTerrain.VolYMin + leftBlock.y * BuildVolumeJob.SizeY) + 1;
            int rightY = wy - ((int)InfiniteLowPolyTerrain.VolYMin + rightBlock.y * BuildVolumeJob.SizeY) + 1;
            int leftZ = wz - leftBlock.z * BuildVolumeJob.SizeZ + 1;
            int rightZ = wz - rightBlock.z * BuildVolumeJob.SizeZ + 1;
            int leftIndex = leftX + BuildVolumeJob.PX * (leftY + BuildVolumeJob.PY * leftZ);
            int rightIndex = rightX + BuildVolumeJob.PX * (rightY + BuildVolumeJob.PY * rightZ);
            leftEditValue = leftEdit[leftIndex];
            rightEditValue = rightEdit[rightIndex];
        }
        Check("dig writes identical density edits to both sides of the shared padding",
            haveEditCopies && leftBlock.x + 1 == rightBlock.x && leftBlock.y == rightBlock.y && leftBlock.z == rightBlock.z &&
            Math.Abs(leftEditValue - rightEditValue) < 1e-6f && Math.Abs(leftEditValue) > 1e-5f,
            "left=" + leftEditValue.ToString("0.000000") + " right=" + rightEditValue.ToString("0.000000") +
            " blocks=" + leftBlock + "/" + rightBlock);

        var volumeBlocks = (IDictionary)Get(T, "volActive");
        bool bothVolumeBlocksReady = volumeBlocks.Contains(leftBlock) && volumeBlocks.Contains(rightBlock) &&
            (bool)Get(volumeBlocks[leftBlock], "ready") && (bool)Get(volumeBlocks[rightBlock], "ready");
        Check("both adjacent underground meshes are rebuilt after boundary digging", bothVolumeBlocksReady,
            "leftActive=" + volumeBlocks.Contains(leftBlock) + " rightActive=" + volumeBlocks.Contains(rightBlock));

        var edited = (System.Collections.IEnumerable)Get(T, "editedChunks");
        int ec = 0; foreach (var _ in edited) ec++;
        var dist = (IDictionary)Get(T, "disturbed");
        Check("dig recorded: edited chunks pinned, disturbed mask filled", ec >= 1 && dist.Count >= 1, "editedChunks=" + ec + " disturbed chunks=" + dist.Count);
        Verify("after dig");

        tgt.transform.position = new Vector3(p.x - 500f, 60f, p.z - 500f);
        ok = Settle(1200);
        Check("world settles after leaving the dig 700 m behind", ok, "");
        int pinnedStillLod0 = 0, pinnedTotal = 0;
        active = (IDictionary)Get(T, "active");
        foreach (var e in (System.Collections.IEnumerable)Get(T, "editedChunks"))
        {
            pinnedTotal++;
            var c = (int2)e;
            if (active.Contains(c) && (int)Get(active[c], "lod") == 0 && (bool)Get(active[c], "vol")) pinnedStillLod0++;
        }
        // 700 м — это дальше радиуса прорисовки (6 чанков = 384 м): чанк выгружен; важно, что правки в памяти остаются
        var editsDict = (IDictionary)Get(T, "edits");
        Check("edits survive unloading and are not forgotten", editsDict.Count > 0, "edit blocks kept=" + editsDict.Count + " pinned loaded as LOD0=" + pinnedStillLod0 + "/" + pinnedTotal);

        // вернулись: яма должна восстановиться из сохранённых правок
        tgt.transform.position = new Vector3(p.x - 150f, 60f, p.z - 150f);   // 210 м от ямы: дальше LOD0, но в зоне видимости
        ok = Settle(1200);
        Check("settles at mid distance from the dig", ok, "");
        active = (IDictionary)Get(T, "active");
        int pinnedLod0 = 0, pinnedLoaded = 0;
        foreach (var e in (System.Collections.IEnumerable)Get(T, "editedChunks"))
        {
            var c = (int2)e;
            if (!active.Contains(c)) continue;
            pinnedLoaded++;
            if ((int)Get(active[c], "lod") == 0 && (bool)Get(active[c], "vol")) pinnedLod0++;
        }
        Check("edited chunks stay full-detail at distance (dig does not vanish)", pinnedLoaded > 0 && pinnedLod0 == pinnedLoaded, "pinned loaded=" + pinnedLoaded + " at LOD0=" + pinnedLod0);
        Verify("mid distance");

        // Regression: short view distances are honoured and LOD presets are not overwritten.
        T.ClearEdits();
        T.lodRadius0 = 2.2f; T.lodRadius1 = 5.5f; T.lodRadius2 = 9.5f; T.lodRadius3 = 16.5f;
        foreach (int radius in new[] { 2, 4 })
        {
            T.viewRadius = radius;
            T.Rebuild();
            ok = Settle(1200);
            Check("view distance " + radius + " is honoured", ok && T.viewRadius == radius && T.lodRadius2 == 9.5f,
                "viewRadius=" + T.viewRadius + " lodRadius2=" + T.lodRadius2 + " chunks=" + T.ActiveChunks);
        }

        // Regression: a fresh load must not build chunks twice because a coarser neighbour appeared later.
        T.viewRadius = 12;
        T.Rebuild();
        int relodsRequested = 0;
        for (int frame = 0; frame < 1200; frame++)
        {
            Frames(1);
            relodsRequested = Math.Max(relodsRequested, ((ICollection)Get(T, "relodQueue")).Count);
        }
        Check("fresh load needs no second build pass", relodsRequested == 0, "queued relods=" + relodsRequested);
        Verify("after fresh load");

        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }
}
