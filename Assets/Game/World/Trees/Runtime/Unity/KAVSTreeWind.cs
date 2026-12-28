using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Optional global wind control. Without it the shaders use a gentle default breeze.</summary>
    [ExecuteAlways]
    public class KAVSTreeWind : MonoBehaviour
    {
        private static readonly int Wind = Shader.PropertyToID("_SPWind");

        [Range(0.01f, 2f)] public float strength = 0.5f;

        private void Update()
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.right;
            Shader.SetGlobalVector(Wind, new Vector4(forward.x, 0f, forward.z, strength));
        }

        private void OnDisable() => Shader.SetGlobalVector(Wind, Vector4.zero);
    }
}
