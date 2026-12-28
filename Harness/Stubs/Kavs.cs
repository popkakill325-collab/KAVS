// Stubs for KAVS types that live outside the Terrain runtime folder.
public static class KavsGraphicsSettings
{
    public static event System.Action<int> PresetChanged { add { } remove { } }
    public static string GetDesktopWaterResourceName() => null;
}

namespace KAVS.Water
{
    public class KAVSUnderwaterController : UnityEngine.MonoBehaviour
    {
        public void CaptureEnvironmentBaseline() { }
    }
}

namespace KAVS.World
{
    // InfiniteTerrain coordinates grass work, but grass rendering/jobs are outside this Harness.
    public sealed class KavsGrass : UnityEngine.MonoBehaviour
    {
        public int PendingJobCount => 0;
        public bool TryScheduleNext(int maxPendingJobs) => false;
        public bool TryApplyNext() => false;
    }
}


// Tree contracts referenced by Terrain runtime. The core Harness checks terrain math/jobs,
// not tree rendering, pooling, chopping, or Unity scene behaviour. These declarations are
// intentionally narrow; production implementations remain under Assets/Game/World/Trees.
namespace KAVS.World.Trees
{
    public enum TreeSpecies
    {
        Oak,
        Birch,
        Pine,
        Spruce,
        Acacia,
        Sakura,
        Palm
    }

    public struct TreeSpawnData
    {
        public float x, y, z;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
    }

    public sealed class TreeKit
    {
        public static TreeKit LoadDefault() => null;
    }
}

namespace KAVS.World.Trees.Chopping
{
    public sealed class KAVSTreeChunk : UnityEngine.MonoBehaviour
    {
        public bool HasPending => false;
        public bool HasFellingTrees => false;
        public void BeginApply(KAVS.World.Trees.TreeKit kit,
            System.Func<ulong, bool> isFelled, System.Action<ulong> markFelled) { }
        public void Enqueue(KAVS.World.Trees.TreeSpawnData spawn) { }
        public void EndApply() { }
        public bool PumpOne() => false;
        public void SetCollisionEnabled(bool enabled) { }
        public void Clear() { }
    }
}
