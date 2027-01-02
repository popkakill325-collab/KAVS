using UnityEngine;

namespace KAVS.World
{
    /// <summary>
    /// Runtime tuning for Point Grass Renderer using its generated procedural Flat blade.
    /// The vendor material and Shader Graph remain in their original third-party folder.
    /// </summary>
    [CreateAssetMenu(menuName = "KAVS/World/Point Grass Profile", fileName = "KAVSPointGrassProfile")]
    public sealed class KavsPointGrassProfile : ScriptableObject
    {
        [Header("Vendor procedural blade")]
        public Material bladeMaterial;
        [Range(0.75f, 1.5f)] public float bladeWidthScale = 1.15f;

        [Header("Distribution")]
        [Range(1f, 96f)] public float pointsPerSquareMetre = 64f;
        [Range(0f, 0.95f)] public float densityCutoff = 0.18f;
        [Range(0.5f, 1f)] public float minimumUpDot = 0.7f;
        public Vector2 lengthMapping = new Vector2(0.3104456f, 1f);

        [Header("KAVS colour response")]
        [ColorUsage(false, true)] public Color rootTint = new Color(0.1625f, 0.65f, 0.20983009f, 1f);
        [ColorUsage(false, true)] public Color tipTint = new Color(0.37500006f, 1f, 0.25f, 1f);
        [ColorUsage(false, true)] public Color subsurfaceTint = new Color(0.34210524f, 0.5f, 0.13157892f, 1f);
        [Range(1f, 2f)] public float topBrightness = 1f;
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
