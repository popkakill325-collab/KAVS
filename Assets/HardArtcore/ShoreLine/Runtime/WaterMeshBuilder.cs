using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Builds flat water meshes in the XZ plane, centered on the origin, facing up.
    /// Layout contract (WaterSurface relies on it): the inner grid's vertices come first, row by row from the
    /// -x/-z corner, so vertex 0 is that corner and vertex 1 is one grid step along +x.
    /// </summary>
    public static class WaterMeshBuilder
    {
        /// <summary>A square grid of <paramref name="resolution"/> x <paramref name="resolution"/> quads.</summary>
        public static Mesh BuildGrid(float size, int resolution)
        {
            Validate(size, resolution);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            AddGrid(size, resolution, vertices, triangles);
            return CreateMesh("Water Grid", vertices, triangles, size);
        }

        /// <summary>
        /// The inner grid plus one ring of long quads reaching <paramref name="outerSize"/>.
        /// Each of the grid's 4*resolution border vertices is shared with the ring, so there are no T-junctions.
        /// </summary>
        public static Mesh BuildOcean(float innerSize, int innerResolution, float outerSize)
        {
            Validate(innerSize, innerResolution);
            if (outerSize <= innerSize)
                throw new ArgumentOutOfRangeException(nameof(outerSize), outerSize, "Outer size must be larger than inner size.");

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            AddGrid(innerSize, innerResolution, vertices, triangles);

            // Border vertex indices in counter-clockwise order seen from above, starting at the -x/-z corner.
            int row = innerResolution + 1;
            var border = new List<int>(4 * innerResolution);
            for (int x = 0; x < innerResolution; x++) border.Add(x);                         // bottom edge, towards +x
            for (int z = 0; z < innerResolution; z++) border.Add(z * row + innerResolution); // right edge, towards +z
            for (int x = innerResolution; x > 0; x--) border.Add(innerResolution * row + x); // top edge, towards -x
            for (int z = innerResolution; z > 0; z--) border.Add(z * row);                   // left edge, towards -z

            // One outer vertex per border vertex, projected radially onto the outer square.
            float outerHalf = outerSize * 0.5f;
            int outerStart = vertices.Count;
            foreach (int b in border)
            {
                var p = vertices[b];
                vertices.Add(p * (outerHalf / Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z))));
            }

            for (int i = 0; i < border.Count; i++)
            {
                int next = (i + 1) % border.Count;
                int b0 = border[i], b1 = border[next];
                int o0 = outerStart + i, o1 = outerStart + next;
                triangles.Add(b0); triangles.Add(b1); triangles.Add(o0);
                triangles.Add(b1); triangles.Add(o1); triangles.Add(o0);
            }

            return CreateMesh("Water Ocean", vertices, triangles, innerSize);
        }

        /// <summary>
        /// A clipmap ocean: the fine centre grid, then square rings each twice as coarse as the one inside it, each ring's
        /// inner edge fanned onto the finer border (no T-junctions), then a flat 4-vertex skirt out to <paramref name="skirtSize"/>.
        /// UV1.x is the ring index: 0 for the centre, Rings + 1 for the skirt's outer corners.
        /// </summary>
        public static Mesh BuildClipmap(OceanLayout layout, float skirtSize)
        {
            if (layout.FineSpacing <= 0f || layout.HalfSizes == null || layout.HalfSizes.Length == 0 || layout.HalfSizes.Length > 8)
                throw new ArgumentException("A layout needs a positive spacing and 1 to 8 half-sizes.", nameof(layout));
            // Every vertex sits on the fine lattice, so positions are kept as integer fine steps.
            float u = layout.FineSpacing;
            int last = layout.Rings;
            var half = new int[last + 1];
            for (int k = 0; k <= last; k++)
            {
                half[k] = Mathf.RoundToInt(layout.HalfSizes[k] / u);
                int next = 2 << k; // the next ring's spacing (the morph target's, beyond the last ring), in fine steps
                if (!Mathf.Approximately(half[k] * u, layout.HalfSizes[k]) || half[k] % next != 0 || (k > 0 && half[k] <= half[k - 1]))
                    throw new ArgumentException($"Half-size {layout.HalfSizes[k]} must grow and be a multiple of {next * u} m.", nameof(layout));
            }
            float skirtHalf = skirtSize * 0.5f;
            if (skirtHalf <= layout.HalfSizes[last])
                throw new ArgumentOutOfRangeException(nameof(skirtSize), skirtSize, "Skirt size must be larger than the last ring.");

            var vertices = new List<Vector3>();
            var ringIds = new List<Vector2>();
            var triangles = new List<int>();
            var index = new Dictionary<(int, int), int>();

            int At(int x, int z, int rotation)
            {
                for (int r = 0; r < rotation; r++) (x, z) = (-z, x); // quarter turns about +y, -z side -> +x -> +z -> -x
                return index[(x, z)];
            }

            void Tri(int a, int b, int c)
            {
                // Winding from geometry: the stitch and skirt reuse one side's pattern rotated four times.
                bool up = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y > 0f;
                triangles.Add(a); triangles.Add(up ? b : c); triangles.Add(up ? c : b);
            }

            for (int k = 0; k <= last; k++)
            {
                int s = 1 << k, n = half[k] / s, hole = k > 0 ? half[k - 1] / s : -1; // in this ring's steps

                // This ring's lattice outside the finer region, row by row from the -x/-z corner (the layout contract for k = 0).
                for (int z = -n; z <= n; z++)
                    for (int x = -n; x <= n; x++)
                        if (Math.Max(Math.Abs(x), Math.Abs(z)) > hole)
                        {
                            index[(x * s, z * s)] = vertices.Count;
                            vertices.Add(new Vector3(x * s * u, 0f, z * s * u));
                            ringIds.Add(new Vector2(k, 0f));
                        }

                for (int z = -n; z < n; z++)
                    for (int x = -n; x < n; x++)
                        if (Math.Max(Math.Min(Math.Abs(x), Math.Abs(x + 1)), Math.Min(Math.Abs(z), Math.Abs(z + 1))) > hole) // all 4 corners exist
                        {
                            int i00 = At(x * s, z * s, 0), i10 = At((x + 1) * s, z * s, 0);
                            int i01 = At(x * s, (z + 1) * s, 0), i11 = At((x + 1) * s, (z + 1) * s, 0);
                            Tri(i00, i01, i10); Tri(i10, i01, i11);
                        }

                if (k == 0) continue;
                // Stitch strip between the finer border (half-size hole*s, step s/2) and this ring's first row (hole+1 steps out).
                // Every coarse square here is split along the grids' own diagonal (-x/+z to +x/-z), with the fine border's odd
                // vertex fanned from one coarse corner: once the morph slides that vertex onto a neighbour (either one), the strip
                // is exactly the coarse grid, so a snap that moves the border over it changes nothing on screen.
                int fine = hole * s, row = (hole + 1) * s, f = s / 2;
                bool GridDiagonal(int a, int b) => (vertices[a].x - vertices[b].x) * (vertices[a].z - vertices[b].z) < 0f;
                for (int r = 0; r < 4; r++)
                {
                    int corner = At(-fine, -fine, r), a = At(-fine, -row, r), b = At(-row, -fine, r), outer = At(-row, -row, r);
                    if (GridDiagonal(corner, outer)) { Tri(corner, a, outer); Tri(corner, outer, b); }
                    else { Tri(corner, a, b); Tri(a, outer, b); }
                    for (int j = -hole; j < hole; j++)
                    {
                        int fe0 = At(j * s, -fine, r), fo = At(j * s + f, -fine, r), fe1 = At((j + 1) * s, -fine, r);
                        int c0 = At(j * s, -row, r), c1 = At((j + 1) * s, -row, r);
                        if (GridDiagonal(fe0, c1)) { Tri(fe0, fo, c1); Tri(fo, fe1, c1); Tri(fe0, c1, c0); }
                        else { Tri(fe0, fo, c0); Tri(fo, fe1, c0); Tri(fe1, c1, c0); }
                    }
                }
            }

            // Skirt: each border vertex of the last ring projected out onto the skirt square, one quad per border segment (as
            // BuildOcean's ring). Fanning a whole side onto two far corners instead makes hundreds of slivers meeting at the
            // horizon, which the GPU shades poorly (measured on the OnePlus 3T, Vulkan).
            int step = 1 << last, edge = half[last], m = edge / step;
            var border = new List<int>(8 * m);
            for (int r = 0; r < 4; r++)
                for (int j = -m; j < m; j++) border.Add(At(j * step, -edge, r)); // counter-clockwise from the -x/-z corner
            int outerStart = vertices.Count;
            foreach (int b in border)
            {
                var p = vertices[b];
                vertices.Add(p * (skirtHalf / Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z))));
                ringIds.Add(new Vector2(last + 1, 0f));
            }
            for (int i = 0; i < border.Count; i++)
            {
                int next = (i + 1) % border.Count;
                Tri(border[i], border[next], outerStart + i);
                Tri(border[next], outerStart + next, outerStart + i);
            }

            // Only what WaterVert reads: position and the ring index (no normals or UV0, which would double every vertex).
            var mesh = new Mesh { name = "Water Clipmap" };
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetUVs(1, ringIds);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Validate(float size, int resolution)
        {
            if (size <= 0f) throw new ArgumentOutOfRangeException(nameof(size), size, "Size must be positive.");
            if (resolution < 1) throw new ArgumentOutOfRangeException(nameof(resolution), resolution, "Resolution must be at least 1.");
        }

        static void AddGrid(float size, int resolution, List<Vector3> vertices, List<int> triangles)
        {
            int row = resolution + 1;
            float half = size * 0.5f, step = size / resolution;
            for (int z = 0; z <= resolution; z++)
                for (int x = 0; x <= resolution; x++)
                    vertices.Add(new Vector3(x * step - half, 0f, z * step - half));

            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    int i = z * row + x;
                    triangles.Add(i); triangles.Add(i + row); triangles.Add(i + 1);
                    triangles.Add(i + 1); triangles.Add(i + row); triangles.Add(i + row + 1);
                }
        }

        static Mesh CreateMesh(string name, List<Vector3> vertices, List<int> triangles, float uvSize)
        {
            var normals = new Vector3[vertices.Count];
            var uvs = new Vector2[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                normals[i] = Vector3.up;
                uvs[i] = new Vector2(vertices[i].x / uvSize + 0.5f, vertices[i].z / uvSize + 0.5f);
            }

            var mesh = new Mesh { name = name };
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
