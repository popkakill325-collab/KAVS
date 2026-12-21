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
