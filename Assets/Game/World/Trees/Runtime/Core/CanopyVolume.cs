using UnityEngine;

namespace KAVS.World.Trees
{
    public enum CanopyKind { None = 0, Card = 1, Core = 2 }

    /// <summary>
    /// Volume data baked into every vertex of a leaf card or inner core (tree local space). The mesh stores it
    /// in TEXCOORD2..5 (half precision); KAVSTreeCanopy.hlsl reads it back.
    /// </summary>
    public struct CanopyVolume
    {
        public Vector3 puffCenter, puffRadii;
        public Vector3 crownCenter;
        public float crownRadius, crownHalfHeight, crownBottom, crownTop;
        /// <summary>Gradient shift of this mass or card.</summary>
        public float tone;
        public CanopyKind kind;
        /// <summary>Bit per light octant: cores hide the whole card from there.</summary>
        public int buried;
    }

    /// <summary>
    /// The crown's shading, as the shader computes it: the impostor baker and the loose twigs use this copy.
    /// Change it together with KAVSTreeCanopy.hlsl.
    /// </summary>
    public static class CanopyShading
    {
        public const float Bands = 4f, BandSoftness = 0.3f, CrownBlend = 0.35f, FragmentBlend = 0.5f;
        /// <summary>Card shade multipliers are stored divided by this in vertex alpha.</summary>
        public const float ShadeRange = 1.25f;

        /// <summary>Position of a point on the base-to-top gradient, 0 (shade) to 1 (light).</summary>
        public static float Height(in CanopyVolume v, Vector3 p)
        {
            float own = Mathf.Clamp01((p.y - v.puffCenter.y) / v.puffRadii.y * 0.5f + 0.5f);
            float high = Mathf.Clamp01((p.y - v.crownBottom) / Mathf.Max(0.1f, v.crownTop - v.crownBottom));
            return Mathf.Clamp01(own * 0.78f + high * 0.42f - 0.12f + v.tone);
        }

        public static float Occlusion(in CanopyVolume v, Vector3 p)
        {
            float own = Mathf.Clamp01((p.y - v.puffCenter.y) / v.puffRadii.y * 0.5f + 0.5f);
            float high = Mathf.Clamp01((p.y - v.crownBottom) / Mathf.Max(0.1f, v.crownTop - v.crownBottom));
            float ao = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(own * 0.7f + high * 0.6f));
            return v.kind == CanopyKind.Core ? ao * 0.82f : ao;
        }

        /// <summary>Soft steps: flat bands of colour with short blends between them.</summary>
        public static float Banded(float t)
        {
            float b = t * Bands, i = Mathf.Floor(b), f = b - i;
            float k = Mathf.Clamp01((f - 0.5f + BandSoftness) / (2f * BandSoftness));
            return Mathf.Clamp01((i + k * k * (3f - 2f * k)) / Bands);
        }

        public static Color Gradient(Color shade, Color mid, Color light, float t) =>
            t < 0.5f ? Color.Lerp(shade, mid, t * 2f) : Color.Lerp(mid, light, t * 2f - 1f);

        private static Vector3 Ellipsoid(Vector3 p, Vector3 center, Vector3 radii) =>
            new Vector3((p.x - center.x) / (radii.x * radii.x), (p.y - center.y) / (radii.y * radii.y),
                (p.z - center.z) / (radii.z * radii.z)).normalized;

        /// <summary>Card and fragment normals blended toward the clump and then the whole crown.</summary>
        public static Vector3 Normal(in CanopyVolume v, Vector3 cardCentre, Vector3 p)
        {
            Vector3 n = Vector3.Lerp(Ellipsoid(cardCentre, v.puffCenter, v.puffRadii),
                Ellipsoid(p, v.puffCenter, v.puffRadii), FragmentBlend).normalized;
            Vector3 crown = Ellipsoid(p, v.crownCenter, new Vector3(v.crownRadius, v.crownHalfHeight, v.crownRadius));
            return (Vector3.Lerp(n, crown, CrownBlend) + Vector3.up * 0.15f).normalized;
        }
    }
}
