using UnityEngine;

namespace KAVS.World.Trees
{
    internal static class TreeMath
    {
        public const float GoldenAngle = 2.39996323f;

        public static Vector3 Horizontal(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

        public static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t);
        }

        /// <summary>Any unit vector perpendicular to n.</summary>
        public static Vector3 Perpendicular(Vector3 n)
        {
            Vector3 r = Mathf.Abs(n.y) < 0.92f ? Vector3.up : Vector3.right;
            return Vector3.Cross(r, n).normalized;
        }

        /// <summary>Golden angle direction i of n, covering the whole sphere from top to bottom.</summary>
        public static Vector3 Sphere(int i, int n, float spin)
        {
            float y = 1f - 2f * (i + 0.5f) / n;
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
            float a = i * GoldenAngle + spin;
            return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }
    }
}
