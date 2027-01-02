using UnityEngine;

namespace KAVS.World
{
    /// <summary>
    /// Runtime references and tuning for the imported Point Grass Renderer vegetation set.
    /// Keep vendor meshes, materials and Shader Graph assets in their original third-party folder.
    /// </summary>
    [CreateAssetMenu(menuName = "KAVS/World/Point Grass Profile", fileName = "KAVSPointGrassProfile")]
    public sealed class KavsPointGrassProfile : ScriptableObject
    {
        [Header("Vendor blade set")]
        public Mesh[] bladeMeshes;
        public Material[] bladeMaterials;
        public float[] meshDensityWeights = { 1f, 0.025f };

        [Header("Distribution")]
        [Range(1f, 30f)] public float pointsPerSquareMetre = 16f;
        [Range(0f, 0.95f)] public float densityCutoff = 0.18f;
        [Range(0.5f, 1f)] public float minimumUpDot = 0.7f;
        public Vector2 lengthMapping = new Vector2(0.3104456f, 1f);

        [Header("KAVS colour response")]
        [ColorUsage(false, true)] public Color rootTint = new Color(0.48f, 0.67f, 0.32f, 1f);
        [ColorUsage(false, true)] public Color tipTint = new Color(1.2f, 1.45f, 0.72f, 1f);
        [ColorUsage(false, true)] public Color subsurfaceTint = new Color(0.22f, 0.40f, 0.14f, 1f);
        [Range(1f, 2f)] public float topBrightness = 1.45f;
        [Range(0f, 2f)] public float subsurfaceDistance = 0.85f;
        [Range(0.5f, 4f)] public float subsurfacePower = 2f;

        [Header("Distance coverage")]
        [Range(0.6f, 0.95f)] public float lodFadeStart = 0.78f;
        [Range(1f, 1.5f)] public float farBladeWidthScale = 1.14f;

        [Header("Vendor wind")]
        public float windScale = 0.25f;
        public Vector2 windNoiseRange = new Vector2(-0.45f, 1f);
        public Vector3 windDirection = new Vector3(0.35f, -0.1f, 0.75f);
        public Vector3 windScroll = new Vector3(0.75f, -0.1f, 0.25f);

        [Header("Bounds")]
        [Min(0.5f)] public float windBoundsPadding = 3f;
        [Min(0.1f)] public float maximumBladeHeight = 1.5f;
    }
}
