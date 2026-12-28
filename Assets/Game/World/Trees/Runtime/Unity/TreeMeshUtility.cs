using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace KAVS.World.Trees
{
    /// <summary>Converts the engine independent data into Unity meshes and textures.</summary>
    public static class TreeMeshUtility
    {
        // one interleaved stream in the attribute order Unity requires; 80 bytes per vertex
        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public Vector3 position;
            public uint normal, tangent;      // SNorm8x4. Cards and cores: shade and light colour
            public Color32 colour;
            public Vector4 uv0;
            public Half4 wind, puffCenter, puffRadii, crownCenter, crownSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Half4
        {
            public ushort x, y, z, w;

            public Half4(float x, float y, float z, float w)
            {
                this.x = Mathf.FloatToHalf(x);
                this.y = Mathf.FloatToHalf(y);
                this.z = Mathf.FloatToHalf(z);
                this.w = Mathf.FloatToHalf(w);
            }
        }

        private static uint SNorm(float x, float y, float z, float w)
        {
            uint Byte(float v) => (uint)(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 127f);
            return Byte(x) | Byte(y) << 8 | Byte(z) << 16 | Byte(w) << 24;
        }

        private static uint Packed(Color32 c) => SNorm(c.r / 127.5f - 1f, c.g / 127.5f - 1f, c.b / 127.5f - 1f, 0f);

        private static VertexAttributeDescriptor Attribute(VertexAttribute a, VertexAttributeFormat format, int size) =>
            new VertexAttributeDescriptor(a, format, size);

        public static Mesh ToMesh(TreeMeshData data, string name)
        {
            var mesh = new Mesh { name = name };
            var vertices = new Vertex[data.VertexCount];
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = data.volumes[i];
                Vector3 n = data.normals[i];
                Vector4 t = data.tangents[i], w = data.uv1[i];
                bool canopy = v.kind != CanopyKind.None;
                vertices[i] = new Vertex
                {
                    position = data.positions[i],
                    normal = canopy ? Packed(data.shadeColours[i]) : SNorm(n.x, n.y, n.z, 0f),
                    // bark keeps its layer in w: -(1 + layer) / 8
                    tangent = canopy ? Packed(data.lightColours[i]) : SNorm(t.x, t.y, t.z, t.w / 8f),
                    colour = data.colors[i],
                    uv0 = data.uv0[i],
                    wind = new Half4(w.x, w.y, w.z, w.w),
                    puffCenter = new Half4(v.puffCenter.x, v.puffCenter.y, v.puffCenter.z, v.buried),
                    puffRadii = new Half4(v.puffRadii.x, v.puffRadii.y, v.puffRadii.z, (int)v.kind),
                    crownCenter = new Half4(v.crownCenter.x, v.crownCenter.y, v.crownCenter.z, v.crownBottom),
                    crownSize = new Half4(v.crownRadius, v.crownHalfHeight, v.crownTop, v.tone)
                };
            }
            mesh.SetVertexBufferParams(vertices.Length,
                Attribute(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                Attribute(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                Attribute(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
                Attribute(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                Attribute(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                Attribute(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
                Attribute(VertexAttribute.TexCoord2, VertexAttributeFormat.Float16, 4),
                Attribute(VertexAttribute.TexCoord3, VertexAttributeFormat.Float16, 4),
                Attribute(VertexAttribute.TexCoord4, VertexAttributeFormat.Float16, 4),
                Attribute(VertexAttribute.TexCoord5, VertexAttributeFormat.Float16, 4));
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length);

            if (data.VertexCount > 65535) mesh.indexFormat = IndexFormat.UInt32;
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
