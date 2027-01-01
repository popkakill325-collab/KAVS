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
    // Terrain keeps its scheduling contract; the Point Grass Renderer / Burst / GPU path is not executed here.
    public sealed class KavsGrass : UnityEngine.MonoBehaviour
    {
        public int PendingJobCount => 0;
        public bool TryScheduleNext(int maxPendingJobs) => false;
        public bool TryApplyNext() => false;
    }
}
