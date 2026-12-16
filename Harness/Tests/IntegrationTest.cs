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
    const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    static void Check(string name, bool ok, string info) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  " + info); if (!ok) fails++; }
    static object Get(object o, string n) { var f = o.GetType().GetField(n, BF); if (f == null) throw new Exception("no field " + n); return f.GetValue(o); }
    static void Set(object o, string n, object v) { o.GetType().GetField(n, BF).SetValue(o, v); }
    static object Call(string m, params object[] a) { var mi = typeof(InfiniteLowPolyTerrain).GetMethod(m, BF); if (mi == null) throw new Exception("no method " + m); return mi.Invoke(T, a); }

    static int Cnt(object o) { return (int)o.GetType().GetProperty("Count").GetValue(o); }

    static void Frames(int n)
    {
        for (int i = 0; i < n; i++) { Time.unscaledTime += 0.05f; Call("LateUpdate"); }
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

        var vols = (IDictionary)Get(T, "volActive");
        int rimBad = 0, notReady = 0;
        foreach (DictionaryEntry kv in vols)
        {
            var vc = kv.Value; int3 c = (int3)kv.Key;
            if (!(bool)Get(vc, "ready")) { notReady++; continue; }
            int snap = (int)Call("SnapMaskFor", c);
            if (snap == 0) continue;
            int want = (int)Call("SkirtMaskFor", c, snap);
            if (want != (int)Get(vc, "rim")) rimBad++;
        }
        Check(phase + ": underground blocks ready, rim skirts match neighbours", notReady == 0 && rimBad == 0, "blocks=" + vols.Count + " notReady=" + notReady + " rimMismatch=" + rimBad);

        // колонки: каждый подземный блок лежит в активном чанке с включённым объёмом
        int orphan = 0;
        foreach (DictionaryEntry kv in vols)
        {
            int3 c = (int3)kv.Key; int k = 2;
            var cc = new int2(c.x >= 0 ? c.x / k : -((-c.x + k - 1) / k), c.z >= 0 ? c.z / k : -((-c.z + k - 1) / k));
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
        T.viewRadius = 6; T.unloadMargin = 1; T.lodRadius0 = 2.2f; T.lodRadius1 = 3.6f; T.lodRadius2 = 5f;
        T.immediateRadius = 1; T.treeRadius = 1; T.maxJobsInFlight = 6; T.maxMeshesPerFrame = 4;
        T.shape.riverWidthScale = 2.5f;   // тяжёлый случай для швов у рек
        Call("OnEnable");
        bool ok = Settle(700);
        Check("initial world settles", ok, "frames ok");
        Verify("start");

        // реки: у чанков с лентой воды есть меш
        var active = (IDictionary)Get(T, "active");
        int withRiver = 0;
        foreach (DictionaryEntry kv in active) { var rg = Get(kv.Value, "riverGO"); if (rg != null && ((GameObject)rg).activeSelf) withRiver++; }
        Console.WriteLine("   chunks with river ribbon (start area): " + withRiver);

        // телепорт к реке: лента воды должна появиться у чанков с руслом, а земля около русла — без щелей между LOD
        tgt.transform.position = new Vector3(1499f, 60f, -594f);
        Settle(900);
        active = (IDictionary)Get(T, "active");
        withRiver = 0;
        foreach (DictionaryEntry kv in active) { var rg = Get(kv.Value, "riverGO"); if (rg != null && ((GameObject)rg).activeSelf) withRiver++; }
        Check("river ribbons are built around a river", withRiver > 0, "chunks with ribbon=" + withRiver);
        Verify("at river");

        // двигаем игрока на 330 м
        tgt.transform.position = new Vector3(40f + 330f, 60f, 40f + 120f);
        ok = Settle(900);
        Check("world settles after moving 350 m", ok, "");
        Verify("moved");

        // копаем рядом с игроком: яма; потом уходим далеко — раскопки должны остаться подробными
        Vector3 p = tgt.transform.position;
        float gh = T.SampleHeight(p.x, p.z);
        T.Terraform(new Vector3(p.x, gh - 1f, p.z), 4.5f, false, 6f);
        T.Terraform(new Vector3(p.x + 6f, gh - 2f, p.z), 4.5f, false, 6f);
        Settle(200);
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

        Console.WriteLine(fails == 0 ? "ALL OK" : ("FAILED: " + fails));
        Environment.Exit(fails);
    }
}
