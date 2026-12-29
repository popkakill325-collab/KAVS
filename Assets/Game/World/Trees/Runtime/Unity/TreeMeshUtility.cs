using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KAVS.World.Trees
{
    /// <summary>Converts the engine independent data into Unity meshes and textures.</summary>
    public static class TreeMeshUtility
    {
        public static Mesh ToMesh(TreeMeshData data, string name)
        {
            var mesh = new Mesh { name = name };
            if (data.VertexCount > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(data.positions);
            mesh.SetNormals(data.normals);
            mesh.SetColors(data.colors);
            mesh.SetUVs(0, data.uv0);
            mesh.SetUVs(1, data.uv1);
            mesh.SetUVs(2, data.uv2);
            mesh.SetTangents(data.tangents);
            var all = new List<int>(data.barkTriangles.Count + data.foliageTriangles.Count);
            all.AddRange(data.barkTriangles);
            all.AddRange(data.foliageTriangles);
            mesh.SetTriangles(all, 0);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            // card corners are added in the vertex shader, so the stored positions are only their centres
            bounds.Expand((data.cardReach + 0.6f) * 2f);
            mesh.bounds = bounds;
            return mesh;
        }

        /// <summary>The two triangle billboard for one row of the impostor atlas.</summary>
        public static Mesh ImpostorMesh(ImpostorFrame frame, int row, int rows, string name)
        {
            float w = frame.halfWidth;
            var mesh = new Mesh { name = name };
            mesh.vertices = new[]
            {
                new Vector3(-w, frame.yMin, 0f), new Vector3(-w, frame.yMax, 0f),
                new Vector3(w, frame.yMax, 0f), new Vector3(w, frame.yMin, 0f)
            };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            var r = new Vector2(row, rows);
            mesh.uv2 = new[] { r, r, r, r };

            // KAVSTreeImpostor.shader always reads TEXCOORD2 as float4 treeData.
            // A standalone prefab LOD4 uses its GameObject transform as the pivot, so
            // this channel must be explicitly zero. The far-chunk combiner overwrites
            // the same channel with per-tree pivot/yaw after CombineMeshes.
            mesh.SetUVs(2, new List<Vector4>(4)
            {
                Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero
            });

            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            // the shader turns the quad around Y, so the bounds must cover every facing
            mesh.bounds = new Bounds(new Vector3(0f, (frame.yMin + frame.yMax) * 0.5f, 0f),
                new Vector3(w * 2f, frame.yMax - frame.yMin, w * 2f));
            return mesh;
        }

        /// <summary>Texture with hand built mips, so alpha coverage survives distance.</summary>
        public static Texture2D ToTexture(List<Color32[]> mips, int width, int height, bool linear, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mips.Count, linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2
            };
            for (int i = 0; i < mips.Count; i++) texture.SetPixels32(mips[i], i);
            texture.Apply(false, false);
            return texture;
        }

        /// <summary>Bark layers of all species as one texture array, so trees keep a single material.</summary>
        public static Texture2DArray BarkArray()
        {
            var layers = BarkSurfaces.Layers;
            var array = new Texture2DArray(BarkSurfaces.Size, BarkSurfaces.Size, layers.Length, TextureFormat.RGBA32, true, true)
            {
                name = "BarkMaps",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            for (int i = 0; i < layers.Length; i++) array.SetPixels32(layers[i], i);
            array.Apply(true, false);
            return array;
        }

        public static List<Color32[]> AtlasMips() =>
            AlphaMips.Build(LeafAtlas.Pixels, LeafAtlas.Width, LeafAtlas.Height, LeafAtlas.Cells, LeafAtlas.Rows);

        public static Texture2D AtlasTexture() =>
            ToTexture(AtlasMips(), LeafAtlas.Width, LeafAtlas.Height, true, "LeafAtlas");
    }
}
