using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Engine independent mesh buffers.
    ///   position : bark vertex, or the CENTRE of a leaf card (all four corners share it)
    ///   color    : rgb = albedo (sRGB), a = ambient occlusion
    ///   uv0      : bark (texture tiles around, tiles along, 0, 0), leaf (atlas u, atlas v, corner x, corner y)
    ///   uv1      : wind (trunk sway, branch bend, branch phase, leaf flutter)
    /// The corner offset is in metres in the view plane; the vertex shader turns the card to the camera.
    /// </summary>
    public sealed class TreeMeshData
    {
        public readonly List<Vector3> positions = new List<Vector3>(8192);
        public readonly List<Vector3> normals = new List<Vector3>(8192);
        public readonly List<Color32> colors = new List<Color32>(8192);
        public readonly List<Vector4> uv0 = new List<Vector4>(8192);
        public readonly List<Vector4> uv1 = new List<Vector4>(8192);
        /// <summary>Foliage volume: xyz = mass centre, w = horizontal radius.</summary>
        public readonly List<Vector4> uv2 = new List<Vector4>(8192);
        /// <summary>Foliage volume: x = mass half-height, y = crown centre, z/w = crown radii.</summary>
        public readonly List<Vector4> uv3 = new List<Vector4>(8192);
        /// <summary>Bark only (zero on leaves): tangent for the normal map, w = -(1 + bark layer).</summary>
        public readonly List<Vector4> tangents = new List<Vector4>(8192);
        public readonly List<int> barkTriangles = new List<int>(8192);
        public readonly List<int> foliageTriangles = new List<int>(8192);
        /// <summary>Largest distance a card corner reaches from its centre (needed for culling bounds).</summary>
        public float cardReach;

        public int VertexCount => positions.Count;
        public int TriangleCount => (barkTriangles.Count + foliageTriangles.Count) / 3;

        public int Add(Vector3 p, Vector3 n, Color32 c, Vector4 a, Vector4 wind,
                       Vector4 tangent = default, Vector4 volumeA = default, Vector4 volumeB = default)
        {
            tangents.Add(tangent);
            positions.Add(p);
            normals.Add(n);
            colors.Add(c);
            uv0.Add(a);
            uv1.Add(wind);
            uv2.Add(volumeA);
            uv3.Add(volumeB);
            return positions.Count - 1;
        }
    }
}
