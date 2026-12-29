using System;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Deterministic placement emitted by the terrain's Burst props job.
    /// Position is local to the owning Terrain chunk. Id is stable for the world seed and grid cell.
    /// Variant follows the compact Tree Kit layout: one slot per regular species, two for Palm.
    /// </summary>
    [Serializable]
    public struct TreeSpawnData
    {
        public float x, y, z;
        public float yawDegrees;
        public float scale;
        public int variant;
        public ulong id;
    }

    /// <summary>
    /// Single source of truth for the island tree presentation distances.
    /// Distances are measured from the camera to the tree's LOD reference point.
    /// The main GameWorld camera is perspective; orthographic support is kept for editor tools.
    /// </summary>
    public static class TreeLODPolicy
    {
        // Keep the expensive geometry only while it materially contributes to the image.
        // LOD0/1/2 preserve the authored canopy; the existing 8-view impostor carries the forest
        // through the far individual-tree range without reducing placement density or crown size.
        public const float FullDetailEnd = 35f;
        public const float MidDetailEnd = 80f;
        public const float ReducedDetailEnd = 140f;
        public const float ImpostorEnd = 250f;

        // Chunk mode uses a short overlap band around the mesh-to-impostor handoff.
        public const float NearRepresentationEnter = 180f;
        public const float NearRepresentationExit = 190f;

        // A position-based cross-fade avoids time-based animation and keeps camera movement deterministic.
        public const float CrossFadeWidth = 0.12f;
        public const float FallbackFieldOfView = 60f;

        public static float ScreenRelativeHeight(float worldSize, float distance, float fieldOfView)
        {
            float halfFov = Mathf.Clamp(fieldOfView, 1f, 179f) * Mathf.Deg2Rad * 0.5f;
            // Unity applies QualitySettings.lodBias to every LODGroup threshold.
            // Compensate here so the authored world-metre bands remain the actual
            // camera distances even when the PC quality profile uses lodBias > 1.
            float lodBias = Mathf.Max(0.1f, QualitySettings.lodBias);
            float thresholdDistance = Mathf.Max(0.01f, distance / lodBias);
            float denominator = 2f * Mathf.Tan(halfFov) * thresholdDistance;
            return Mathf.Clamp(worldSize / denominator, 0.0001f, 0.99f);
        }

        public static float ScreenRelativeHeightOrthographic(float worldSize, float orthographicSize)
        {
            float lodBias = Mathf.Max(0.1f, QualitySettings.lodBias);
            return Mathf.Clamp(worldSize * lodBias /
                (2f * Mathf.Max(0.01f, orthographicSize)), 0.0001f, 0.99f);
        }
    }
}