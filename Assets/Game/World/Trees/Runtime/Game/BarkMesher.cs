using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Unified implicit bark surface with authored taper, root flare, and species-specific LOD.</summary>
    internal static class BarkMesher
    {
        public static void Build(TreeMeshData mesh, TreeShape tree, TreeDetail detail)
        {
            // Palms retain their authored ringed trunk. The other species are generated as one
            // implicit wood surface, so branch roots are unions rather than intersecting tubes.
            if (tree.settings.species == TreeSpecies.Palm)
            {
                foreach (var limb in tree.limbs)
                {
                    int sides = detail == TreeDetail.Lod0 ? 10 : detail == TreeDetail.Lod1 ? 8 : 5;
                    int segments = detail == TreeDetail.Lod0 ? PalmRings(limb) * 2 :
                                   detail == TreeDetail.Lod1 ? 12 : 4;
                    Tube(mesh, tree, limb, sides, segments, detail == TreeDetail.Lod0);
                }
                return;
            }

            BuildUnifiedWood(mesh, tree, detail);
        }

        private sealed class CurveData
        {
            public Limb limb;
            public int index;
            public Vector3[] points;
            public Vector3[] tangents;
            public Vector3[] frameNormals;
            public float[] radii;
            public float[] parameters;
            public float[] arcLengths;
            public float maxRadius;
            public float length;
        }

        private struct SurfaceInfo
        {
            public int limbIndex;
            public float u;
            public float wraps;
        }

        private static readonly int[,] Tetrahedra =
        {
            { 0, 5, 1, 6 }, { 0, 1, 2, 6 }, { 0, 2, 3, 6 },
            { 0, 3, 7, 6 }, { 0, 7, 4, 6 }, { 0, 4, 5, 6 }
        };

        /// <summary>
        /// Builds all woody limbs from a smooth minimum of their tapered Bezier distance fields.
        /// Marching tetrahedra creates a single closed surface through forks and branch roots.
        /// This runs during Tree Kit baking; no runtime voxelization is involved.
        /// </summary>
        private static void BuildUnifiedWood(TreeMeshData mesh, TreeShape tree, TreeDetail detail)
        {
            int curveSteps = detail == TreeDetail.Lod0 ? 18 : detail == TreeDetail.Lod1 ? 12 : 8;
            // Birch retains the finer far-grid because its mast is very slim. Spruce
            // now has real woody tier branches; its LOD2 grid must stay coarse enough
            // that the retained lower limbs do not consume the foliage budget.
            float lod2CellSize = tree.settings.species == TreeSpecies.Birch ? 0.42f : 0.62f;
            float cellSize = detail == TreeDetail.Lod0 ? 0.25f :
                             detail == TreeDetail.Lod1 ? 0.37f : lod2CellSize;
            var curves = new List<CurveData>(tree.limbs.Count);
            Vector3 boundsMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 boundsMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int i = 0; i < tree.limbs.Count; i++)
            {
                Limb limb = tree.limbs[i];
                if (detail == TreeDetail.Lod2 && (limb.level > 1 || (limb.level == 1 && limb.r0 < 0.11f)))
                    continue;

                var curve = new CurveData
                {
                    limb = limb,
                    index = i,
                    points = new Vector3[curveSteps + 1],
                    tangents = new Vector3[curveSteps + 1],
                    frameNormals = new Vector3[curveSteps + 1],
                    radii = new float[curveSteps + 1],
                    parameters = new float[curveSteps + 1],
                    arcLengths = new float[curveSteps + 1]
                };

                for (int s = 0; s <= curveSteps; s++)
                {
                    float t = s / (float)curveSteps;
                    Vector3 p = limb.Point(t);
                    float radius = limb.Radius(t);
                    curve.points[s] = p;
                    curve.radii[s] = radius;
                    curve.parameters[s] = t;
                    curve.maxRadius = Mathf.Max(curve.maxRadius, radius);
                    if (s > 0) curve.length += Vector3.Distance(curve.points[s - 1], p);
                    curve.arcLengths[s] = curve.length;
                }
                BuildCurveFrames(curve);

                float flare = limb.level == 0 ? 2.2f : 1.1f;
                float expansion = curve.maxRadius * flare + cellSize * 2.5f;
                for (int s = 0; s <= curveSteps; s++)
                {
                    Vector3 p = curve.points[s];
                    boundsMin = new Vector3(Mathf.Min(boundsMin.x, p.x - expansion),
                        Mathf.Min(boundsMin.y, p.y - expansion), Mathf.Min(boundsMin.z, p.z - expansion));
                    boundsMax = new Vector3(Mathf.Max(boundsMax.x, p.x + expansion),
                        Mathf.Max(boundsMax.y, p.y + expansion), Mathf.Max(boundsMax.z, p.z + expansion));
                }
                curves.Add(curve);
            }

            if (curves.Count == 0) return;

            Vector3 origin = boundsMin;
            int nx = Mathf.Max(2, Mathf.CeilToInt((boundsMax.x - boundsMin.x) / cellSize) + 1);
            int ny = Mathf.Max(2, Mathf.CeilToInt((boundsMax.y - boundsMin.y) / cellSize) + 1);
            int nz = Mathf.Max(2, Mathf.CeilToInt((boundsMax.z - boundsMin.z) / cellSize) + 1);
            long nodeCountLong = (long)nx * ny * nz;
            long cellCountLong = (long)(nx - 1) * (ny - 1) * (nz - 1);
            if (nodeCountLong > 8000000L || cellCountLong > 8000000L)
                throw new System.InvalidOperationException("Tree bark field exceeded its safe bake-grid limit.");

            int nodeCount = (int)nodeCountLong;
            int cellsX = nx - 1, cellsY = ny - 1, cellsZ = nz - 1;
            var active = new bool[(int)cellCountLong];
            var activeCells = new List<int>(Mathf.Min((int)cellCountLong, 32768));

            // Mark only cells close to a curve segment. The sparse band keeps bake cost low
            // even for tall trees with a large empty bounding box.
            foreach (CurveData curve in curves)
            {
                float flare = curve.limb.level == 0 ? 2.2f : 1.1f;
                for (int s = 0; s < curve.points.Length - 1; s++)
                {
                    Vector3 a = curve.points[s], b = curve.points[s + 1];
                    float pad = Mathf.Max(curve.radii[s], curve.radii[s + 1]) * flare + cellSize * 2.1f;
                    int minX = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, b.x) - pad - origin.x) / cellSize), 0, cellsX - 1);
                    int maxX = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.x, b.x) + pad - origin.x) / cellSize), 0, cellsX - 1);
                    int minY = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.y, b.y) - pad - origin.y) / cellSize), 0, cellsY - 1);
                    int maxY = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.y, b.y) + pad - origin.y) / cellSize), 0, cellsY - 1);
                    int minZ = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, b.z) - pad - origin.z) / cellSize), 0, cellsZ - 1);
                    int maxZ = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.z, b.z) + pad - origin.z) / cellSize), 0, cellsZ - 1);

                    for (int z = minZ; z <= maxZ; z++)
                        for (int y = minY; y <= maxY; y++)
                            for (int x = minX; x <= maxX; x++)
                            {
                                int cell = (z * cellsY + y) * cellsX + x;
                                if (!active[cell])
                                {
                                    active[cell] = true;
                                    activeCells.Add(cell);
                                }
                            }
                }
            }

            var field = new float[nodeCount];
            var sampled = new bool[nodeCount];
            var edgeVertices = new Dictionary<long, int>(Mathf.Min(activeCells.Count * 2, 65536));
            var vertexInfo = new List<SurfaceInfo>(8192);
            int[,] corner = { { 0, 0, 0 }, { 1, 0, 0 }, { 1, 1, 0 }, { 0, 1, 0 },
                              { 0, 0, 1 }, { 1, 0, 1 }, { 1, 1, 1 }, { 0, 1, 1 } };
            int[] cubeNodes = new int[8];
            float[] cubeValues = new float[8];

            foreach (int cell in activeCells)
            {
                int x = cell % cellsX;
                int y = (cell / cellsX) % cellsY;
                int z = cell / (cellsX * cellsY);
                bool hasInside = false, hasOutside = false;

                for (int c = 0; c < 8; c++)
                {
                    int ix = x + corner[c, 0], iy = y + corner[c, 1], iz = z + corner[c, 2];
                    int id = (iz * ny + iy) * nx + ix;
                    cubeNodes[c] = id;
                    if (!sampled[id])
                    {
                        Vector3 p = origin + new Vector3(ix * cellSize, iy * cellSize, iz * cellSize);
                        float value = EvaluateField(p, curves);
                        // Keep the zero crossing away from lattice corners. A node value
                        // inside this narrow band can otherwise create near-zero triangles
                        // that the mesh builder must discard, opening tiny holes.
                        float zeroBand = cellSize * 0.025f;
                        if (Mathf.Abs(value) < zeroBand)
                            value = value < 0f ? -zeroBand : zeroBand;
                        field[id] = value;
                        sampled[id] = true;
                    }
                    cubeValues[c] = field[id];
                    if (field[id] < 0f) hasInside = true;
                    else hasOutside = true;
                }

                if (!hasInside || !hasOutside) continue;

                for (int t = 0; t < 6; t++)
                {
                    int a = cubeNodes[Tetrahedra[t, 0]];
                    int b = cubeNodes[Tetrahedra[t, 1]];
                    int c = cubeNodes[Tetrahedra[t, 2]];
                    int d = cubeNodes[Tetrahedra[t, 3]];
                    float va = cubeValues[Tetrahedra[t, 0]];
                    float vb = cubeValues[Tetrahedra[t, 1]];
                    float vc = cubeValues[Tetrahedra[t, 2]];
                    float vd = cubeValues[Tetrahedra[t, 3]];
                    PolygoniseTetra(mesh, vertexInfo, edgeVertices, a, b, c, d, va, vb, vc, vd,
                        origin, cellSize, nx, ny, curves, tree, detail);
                }
            }

            // The implicit field creates rounded, closed ends for the standing tree's trunk
            // and terminal limbs. These are not the cut faces used by the chopping system.
            RecalculateUnifiedNormals(mesh);
        }

        /// <summary>
        /// Rebuild smooth normals from the oriented extracted surface. Vertices duplicated only
        /// for a bark UV seam share one normal, so the seam cannot produce a lighting discontinuity.
        /// </summary>
        private static void RecalculateUnifiedNormals(TreeMeshData mesh)
        {
            var sums = new Dictionary<Vector3, Vector3>(mesh.VertexCount);
            for (int i = 0; i < mesh.barkTriangles.Count; i += 3)
            {
                int a = mesh.barkTriangles[i], b = mesh.barkTriangles[i + 1], c = mesh.barkTriangles[i + 2];
                Vector3 face = Vector3.Cross(mesh.positions[b] - mesh.positions[a],
                    mesh.positions[c] - mesh.positions[a]);
                AddNormal(sums, mesh.positions[a], face);
                AddNormal(sums, mesh.positions[b], face);
                AddNormal(sums, mesh.positions[c], face);
            }

            for (int i = 0; i < mesh.VertexCount; i++)
                if (sums.TryGetValue(mesh.positions[i], out Vector3 normal) && normal.sqrMagnitude > 1e-12f)
                    mesh.normals[i] = normal.normalized;
        }

        private static void AddNormal(Dictionary<Vector3, Vector3> sums, Vector3 position, Vector3 normal)
        {
            if (sums.TryGetValue(position, out Vector3 sum)) sums[position] = sum + normal;
            else sums.Add(position, normal);
        }

        private static void PolygoniseTetra(TreeMeshData mesh, List<SurfaceInfo> info,
            Dictionary<long, int> edgeVertices, int a, int b, int c, int d,
            float va, float vb, float vc, float vd, Vector3 origin, float cellSize,
            int nx, int ny, List<CurveData> curves, TreeShape tree, TreeDetail detail)
        {
            Vector3 pa = NodePosition(a, origin, cellSize, nx, ny);
            Vector3 pb = NodePosition(b, origin, cellSize, nx, ny);
            Vector3 pc = NodePosition(c, origin, cellSize, nx, ny);
            Vector3 pd = NodePosition(d, origin, cellSize, nx, ny);
            Vector3 e1 = pb - pa, e2 = pc - pa, e3 = pd - pa;
            float determinant = Vector3.Dot(e1, Vector3.Cross(e2, e3));
            Vector3 outward = Vector3.Cross(e2, e3) * (vb - va) +
                              Vector3.Cross(e3, e1) * (vc - va) +
                              Vector3.Cross(e1, e2) * (vd - va);
            if (determinant < 0f) outward = -outward;

            int inside = (va < 0f ? 1 : 0) + (vb < 0f ? 1 : 0) +
                         (vc < 0f ? 1 : 0) + (vd < 0f ? 1 : 0);
            if (inside == 0 || inside == 4) return;

            if (inside == 1)
            {
                int i;
                int o0, o1, o2;
                float fi;
                if (va < 0f) { i = a; o0 = b; o1 = c; o2 = d; fi = va; }
                else if (vb < 0f) { i = b; o0 = a; o1 = c; o2 = d; fi = vb; }
                else if (vc < 0f) { i = c; o0 = a; o1 = b; o2 = d; fi = vc; }
                else { i = d; o0 = a; o1 = b; o2 = c; fi = vd; }
                float f0 = o0 == a ? va : o0 == b ? vb : o0 == c ? vc : vd;
                float f1 = o1 == a ? va : o1 == b ? vb : o1 == c ? vc : vd;
                float f2 = o2 == a ? va : o2 == b ? vb : o2 == c ? vc : vd;
                int p0 = EdgeVertex(mesh, info, edgeVertices, i, o0, fi, f0, origin, cellSize, nx, ny, curves, tree);
                int p1 = EdgeVertex(mesh, info, edgeVertices, i, o1, fi, f1, origin, cellSize, nx, ny, curves, tree);
                int p2 = EdgeVertex(mesh, info, edgeVertices, i, o2, fi, f2, origin, cellSize, nx, ny, curves, tree);
                AddTriangle(mesh, info, p0, p1, p2, outward);
                return;
            }

            if (inside == 3)
            {
                int o;
                int i0, i1, i2;
                float fo;
                if (va >= 0f) { o = a; i0 = b; i1 = c; i2 = d; fo = va; }
                else if (vb >= 0f) { o = b; i0 = a; i1 = c; i2 = d; fo = vb; }
                else if (vc >= 0f) { o = c; i0 = a; i1 = b; i2 = d; fo = vc; }
                else { o = d; i0 = a; i1 = b; i2 = c; fo = vd; }
                float f0 = i0 == a ? va : i0 == b ? vb : i0 == c ? vc : vd;
                float f1 = i1 == a ? va : i1 == b ? vb : i1 == c ? vc : vd;
                float f2 = i2 == a ? va : i2 == b ? vb : i2 == c ? vc : vd;
                int p0 = EdgeVertex(mesh, info, edgeVertices, o, i0, fo, f0, origin, cellSize, nx, ny, curves, tree);
                int p1 = EdgeVertex(mesh, info, edgeVertices, o, i1, fo, f1, origin, cellSize, nx, ny, curves, tree);
                int p2 = EdgeVertex(mesh, info, edgeVertices, o, i2, fo, f2, origin, cellSize, nx, ny, curves, tree);
                AddTriangle(mesh, info, p0, p1, p2, outward);
                return;
            }

            int in0 = -1, in1 = -1, out0 = -1, out1 = -1;
            float fin0 = 0f, fin1 = 0f, fout0 = 0f, fout1 = 0f;
            if (va < 0f) { in0 = a; fin0 = va; } else { out0 = a; fout0 = va; }
            if (vb < 0f) { if (in0 < 0) { in0 = b; fin0 = vb; } else { in1 = b; fin1 = vb; } }
            else { if (out0 < 0) { out0 = b; fout0 = vb; } else { out1 = b; fout1 = vb; } }
            if (vc < 0f) { if (in0 < 0) { in0 = c; fin0 = vc; } else { in1 = c; fin1 = vc; } }
            else { if (out0 < 0) { out0 = c; fout0 = vc; } else { out1 = c; fout1 = vc; } }
            if (vd < 0f) { if (in0 < 0) { in0 = d; fin0 = vd; } else { in1 = d; fin1 = vd; } }
            else { if (out0 < 0) { out0 = d; fout0 = vd; } else { out1 = d; fout1 = vd; } }

            int q0 = EdgeVertex(mesh, info, edgeVertices, in0, out0, fin0, fout0, origin, cellSize, nx, ny, curves, tree);
            int q1 = EdgeVertex(mesh, info, edgeVertices, in0, out1, fin0, fout1, origin, cellSize, nx, ny, curves, tree);
            int q2 = EdgeVertex(mesh, info, edgeVertices, in1, out0, fin1, fout0, origin, cellSize, nx, ny, curves, tree);
            int q3 = EdgeVertex(mesh, info, edgeVertices, in1, out1, fin1, fout1, origin, cellSize, nx, ny, curves, tree);
            AddTriangle(mesh, info, q0, q1, q2, outward);
            AddTriangle(mesh, info, q1, q3, q2, outward);
        }

        private static int EdgeVertex(TreeMeshData mesh, List<SurfaceInfo> info,
            Dictionary<long, int> edgeVertices, int a, int b, float va, float vb,
            Vector3 origin, float cellSize, int nx, int ny, List<CurveData> curves, TreeShape tree)
        {
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            long key = ((long)lo << 32) | (uint)hi;
            if (edgeVertices.TryGetValue(key, out int existing)) return existing;

            float t = Mathf.Clamp01(va / (va - vb));
            Vector3 pa = NodePosition(a, origin, cellSize, nx, ny);
            Vector3 pb = NodePosition(b, origin, cellSize, nx, ny);
            Vector3 p = Vector3.Lerp(pa, pb, t);
            int index = AddSurfaceVertex(mesh, info, p, cellSize, curves, tree);
            edgeVertices.Add(key, index);
            return index;
        }

        private static Vector3 NodePosition(int id, Vector3 origin, float cellSize, int nx, int ny)
        {
            int x = id % nx;
            int y = (id / nx) % ny;
            int z = id / (nx * ny);
            return origin + new Vector3(x * cellSize, y * cellSize, z * cellSize);
        }

        private static int AddSurfaceVertex(TreeMeshData mesh, List<SurfaceInfo> info,
            Vector3 p, float cellSize, List<CurveData> curves, TreeShape tree)
        {
            EvaluateField(p, curves, out int nearest, out float t, out Vector3 centre, out float radius);
            CurveData curve = curves[nearest];
            Limb limb = curve.limb;
            float epsilon = Mathf.Max(0.01f, cellSize * 0.25f);
            Vector3 dx = Vector3.right * epsilon, dy = Vector3.up * epsilon, dz = Vector3.forward * epsilon;
            Vector3 normal = new Vector3(
                EvaluateField(p + dx, curves) - EvaluateField(p - dx, curves),
                EvaluateField(p + dy, curves) - EvaluateField(p - dy, curves),
                EvaluateField(p + dz, curves) - EvaluateField(p - dz, curves)).normalized;
            if (normal.sqrMagnitude < 0.5f) normal = (p - centre).normalized;
            if (normal.sqrMagnitude < 0.5f) normal = Vector3.up;

            CurveFrame(curve, t, out Vector3 tangent, out Vector3 frameNormal, out Vector3 binormal);
            Vector3 radial = p - centre;
            radial = (radial - tangent * Vector3.Dot(radial, tangent)).normalized;
            if (radial.sqrMagnitude < 0.5f) radial = frameNormal;
            float angle = Mathf.Atan2(Vector3.Dot(radial, binormal), Vector3.Dot(radial, frameNormal));

            float circumference = Mathf.PI * 2f * limb.r0;
            float wraps = Mathf.Max(1, Mathf.RoundToInt(circumference / BarkSurfaces.Tile));
            float stretch = limb.level == 0 ? 1f :
                Mathf.Clamp(wraps * BarkSurfaces.Tile / Mathf.Max(0.01f, circumference), 1f, 2.5f);
            float v = CurveArcLength(curve, t) * stretch / BarkSurfaces.Tile;
            float u = (angle + Mathf.PI) / (Mathf.PI * 2f) * wraps;

            float inside = tree.settings.species == TreeSpecies.Palm
                ? Mathf.Clamp01((p.y - limb.d.y + 1.4f) / 1.4f)
                : Mathf.Clamp01((p.y - tree.crownBottom + 0.6f) / 1.8f);
            float ground = limb.level == 0 ? Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(p.y / 0.8f)) : 1f;
            Color colour = tree.settings.barkTint * ground;
            float ao = Mathf.Lerp(1f, 0.45f, inside);
            float sway = Mathf.Pow(Mathf.Clamp01(p.y / Mathf.Max(0.1f, tree.height)), 1.8f);
            float phase = limb.phase;
            if (limb.level == 1 && limb.parentIndex >= 0 && limb.parentIndex < tree.limbs.Count)
            {
                float phaseBlend = Mathf.Clamp01(t / 0.22f);
                phaseBlend *= phaseBlend * (3f - 2f * phaseBlend);
                phase = Mathf.Lerp(tree.limbs[limb.parentIndex].phase, limb.phase, phaseBlend);
            }
            Vector4 wind = new Vector4(sway, limb.Bend(t), phase, 0f);
            Vector3 around = binormal * Mathf.Cos(angle) - frameNormal * Mathf.Sin(angle);
            int index = mesh.Add(p, normal,
                new Color(Mathf.Clamp01(colour.r), Mathf.Clamp01(colour.g), Mathf.Clamp01(colour.b), ao),
                new Vector4(u, v, 0f, 0f), wind,
                new Vector4(around.x, around.y, around.z, -1f - (int)tree.settings.species));
            info.Add(new SurfaceInfo { limbIndex = curve.index, u = u, wraps = wraps });
            return index;
        }

        private static void AddTriangle(TreeMeshData mesh, List<SurfaceInfo> info,
            int a, int b, int c, Vector3 outward)
        {
            // UV seams must split vertices, but positions remain coincident and the physical
            // surface remains closed. The CPU topology audit welds these seam positions.
            if (info[a].limbIndex == info[b].limbIndex && info[b].limbIndex == info[c].limbIndex)
            {
                float wraps = info[a].wraps;
                float min = Mathf.Min(info[a].u, Mathf.Min(info[b].u, info[c].u));
                float max = Mathf.Max(info[a].u, Mathf.Max(info[b].u, info[c].u));
                if (max - min > wraps * 0.5f)
                {
                    if (info[a].u < wraps * 0.5f) a = ShiftU(mesh, info, a, wraps);
                    if (info[b].u < wraps * 0.5f) b = ShiftU(mesh, info, b, wraps);
                    if (info[c].u < wraps * 0.5f) c = ShiftU(mesh, info, c, wraps);
                }
            }

            Vector3 face = Vector3.Cross(mesh.positions[b] - mesh.positions[a], mesh.positions[c] - mesh.positions[a]);
            if (face.sqrMagnitude <= 1e-12f) return;
            if (Vector3.Dot(face, outward) < 0f) { int swap = b; b = c; c = swap; }
            mesh.barkTriangles.Add(a); mesh.barkTriangles.Add(b); mesh.barkTriangles.Add(c);
        }

        private static int ShiftU(TreeMeshData mesh, List<SurfaceInfo> info, int source, float offset)
        {
            Vector4 uv = mesh.uv0[source];
            uv.x += offset;
            int clone = mesh.Add(mesh.positions[source], mesh.normals[source], mesh.colors[source],
                uv, mesh.uv1[source], mesh.tangents[source], mesh.uv2[source]);
            SurfaceInfo old = info[source];
            info.Add(new SurfaceInfo { limbIndex = old.limbIndex, u = old.u + offset, wraps = old.wraps });
            return clone;
        }

        private static float EvaluateField(Vector3 p, List<CurveData> curves) =>
            EvaluateFieldValue(p, curves);

        private static float EvaluateFieldValue(Vector3 p, List<CurveData> curves)
        {
            float field = float.MaxValue;
            for (int i = 0; i < curves.Count; i++)
            {
                float distance = CurveDistance(p, curves[i], out float t, out Vector3 centre, out float radius);
                if (field == float.MaxValue)
                {
                    field = distance;
                }
                else
                {
                    // The blend width belongs to this curve, not to whichever segment happens
                    // to be nearest at this sample. A spatially changing k would make the field
                    // discontinuous where the nearest branch changes.
                    float blend = Mathf.Clamp(curves[i].maxRadius * 0.8f, 0.025f, 0.14f);
                    field = SmoothMin(field, distance, blend);
                }
            }
            return field;
        }

        private static void EvaluateField(Vector3 p, List<CurveData> curves,
            out int nearest, out float nearestT, out Vector3 nearestCentre, out float nearestRadius)
        {
            nearest = -1;
            nearestT = 0f;
            nearestCentre = Vector3.zero;
            nearestRadius = 0f;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < curves.Count; i++)
            {
                float distance = CurveDistance(p, curves[i], out float t, out Vector3 centre, out float radius);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = i;
                    nearestT = t;
                    nearestCentre = centre;
                    nearestRadius = radius;
                }
            }
        }

        private static float CurveDistance(Vector3 p, CurveData curve,
            out float nearestT, out Vector3 nearestCentre, out float nearestRadius)
        {
            float best = float.MaxValue;
            nearestT = 0f;
            nearestCentre = curve.points[0];
            nearestRadius = curve.radii[0];
            for (int i = 0; i < curve.points.Length - 1; i++)
            {
                Vector3 a = curve.points[i], axis = curve.points[i + 1] - a;
                float lengthSq = axis.sqrMagnitude;
                float along = lengthSq > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, axis) / lengthSq) : 0f;
                Vector3 centre = a + axis * along;
                float t = Mathf.Lerp(curve.parameters[i], curve.parameters[i + 1], along);
                float radius = Mathf.Lerp(curve.radii[i], curve.radii[i + 1], along);
                if (curve.limb.level == 0)
                {
                    float foot = Mathf.Clamp01(1f - Mathf.Max(0f, centre.y) / (curve.limb.r0 * 2.6f));
                    foot *= foot;
                    Vector3 radial = new Vector3(p.x - centre.x, 0f, p.z - centre.z).normalized;
                    float angle = Mathf.Atan2(radial.x, radial.z);
                    radius *= 1f + foot * (0.75f + 0.4f * Mathf.Max(0f, Mathf.Sin(angle * 4f)));
                }
                float distance = Vector3.Distance(p, centre) - radius;
                if (distance < best)
                {
                    best = distance;
                    nearestT = t;
                    nearestCentre = centre;
                    nearestRadius = radius;
                }
            }
            return best;
        }

        /// <summary>
        /// Build a rotation-minimising frame along the sampled Bezier. Recomputing a
        /// perpendicular from world-up at every point introduces a hard basis switch when
        /// the tangent crosses the near-vertical threshold; bark UVs and normal-map tangents
        /// then appear to spin around an otherwise smooth branch.
        /// </summary>
        private static void BuildCurveFrames(CurveData curve)
        {
            int count = curve.points.Length;
            for (int i = 0; i < count; i++)
            {
                int before = Mathf.Max(0, i - 1);
                int after = Mathf.Min(count - 1, i + 1);
                Vector3 tangent = (curve.points[after] - curve.points[before]).normalized;
                if (tangent.sqrMagnitude < 0.5f)
                    tangent = i > 0 ? curve.tangents[i - 1] : Vector3.up;
                curve.tangents[i] = tangent;
            }

            curve.frameNormals[0] = TreeMath.Perpendicular(curve.tangents[0]);
            for (int i = 1; i < count; i++)
            {
                Vector3 previousTangent = curve.tangents[i - 1];
                Vector3 tangent = curve.tangents[i];
                Vector3 normal = curve.frameNormals[i - 1];
                Vector3 axis = Vector3.Cross(previousTangent, tangent);
                float sin = axis.magnitude;
                float cos = Mathf.Clamp(Vector3.Dot(previousTangent, tangent), -1f, 1f);

                if (sin > 1e-5f)
                {
                    axis /= sin;
                    normal = normal * cos + Vector3.Cross(axis, normal) * sin +
                             axis * Vector3.Dot(axis, normal) * (1f - cos);
                }

                normal = (normal - tangent * Vector3.Dot(normal, tangent)).normalized;
                if (normal.sqrMagnitude < 0.5f)
                    normal = TreeMath.Perpendicular(tangent);
                curve.frameNormals[i] = normal;
            }
        }

        private static void CurveFrame(CurveData curve, float t,
            out Vector3 tangent, out Vector3 normal, out Vector3 binormal)
        {
            float sample = Mathf.Clamp01(t) * (curve.tangents.Length - 1);
            int index = Mathf.Min(curve.tangents.Length - 2, Mathf.FloorToInt(sample));
            float blend = sample - index;
            tangent = Vector3.Lerp(curve.tangents[index], curve.tangents[index + 1], blend).normalized;
            normal = Vector3.Lerp(curve.frameNormals[index], curve.frameNormals[index + 1], blend);
            normal = (normal - tangent * Vector3.Dot(normal, tangent)).normalized;
            if (normal.sqrMagnitude < 0.5f)
                normal = TreeMath.Perpendicular(tangent);
            binormal = Vector3.Cross(normal, tangent).normalized;
        }

        private static float CurveArcLength(CurveData curve, float t)
        {
            float sample = Mathf.Clamp01(t) * (curve.arcLengths.Length - 1);
            int index = Mathf.Min(curve.arcLengths.Length - 2, Mathf.FloorToInt(sample));
            return Mathf.Lerp(curve.arcLengths[index], curve.arcLengths[index + 1], sample - index);
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }
        /// <summary>
        /// The rings of the close-up trunk, continued along the most upright limb that leaves its top.
        /// </summary>
        public static SpineRing[] Spine(TreeShape tree)
        {
            var scratch = new TreeMeshData();
            var rings = new List<SpineRing>(32);
            var trunk = tree.limbs[0];
            bool palm = tree.settings.species == TreeSpecies.Palm;
            Tube(scratch, tree, trunk, palm ? 10 : 14, palm ? PalmRings(trunk) * 2 : 18, true, rings);

            Limb leader = null;
            float best = 0f;
            foreach (var limb in tree.limbs)
            {
                if (limb.level != 1) continue;
                if (limb.parentIndex >= 0 && limb.parentIndex != 0) continue;
                if (Vector3.Distance(limb.a, trunk.d) > 0.05f) continue;
                float upright = (limb.d - limb.a).normalized.y;
                if (upright > best) { best = upright; leader = limb; }
            }
            if (leader != null && !palm) Tube(scratch, tree, leader, 8, 9, true, rings);
            return rings.ToArray();
        }

        /// <summary>Number of leaf scars up a palm trunk.</summary>
        private static int PalmRings(Limb trunk) => Mathf.RoundToInt(trunk.d.y * 2.1f);

        private static void Tube(TreeMeshData mesh, TreeShape tree, Limb limb, int sides, int segments, bool closeUp,
                                 List<SpineRing> spine = null)
        {
            int ring = sides + 1, start = mesh.VertexCount;
            bool palm = tree.settings.species == TreeSpecies.Palm;
            // whole tiles around the limb so the seam closes; thin limbs stretch along to keep the aspect
            float circumference = Mathf.PI * 2f * limb.r0;
            float wraps = Mathf.Max(1, Mathf.RoundToInt(circumference / BarkSurfaces.Tile));
            float stretch = limb.level == 0 ? 1f : Mathf.Clamp(wraps * BarkSurfaces.Tile / circumference, 1f, 2.5f);
            float layer = (int)tree.settings.species;
            int rings = palm ? PalmRings(limb) : 0;
            Vector3 normal = TreeMath.Perpendicular((limb.Point(0.05f) - limb.a).normalized);
            Vector3 previous = limb.a;
            float length = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                // rings crowd toward the foot of the trunk, where the flare bends fastest
                if (limb.level == 0 && !(palm && closeUp)) t = Mathf.Lerp(t, t * t, 0.55f);
                Vector3 p = limb.Point(t);
                Vector3 tangent = (limb.Point(Mathf.Min(1f, t + 0.03f)) - limb.Point(Mathf.Max(0f, t - 0.03f))).normalized;
                // the flared foot stays level with the ground even when the trunk leaves it at an angle
                float level = limb.level == 0 ? Mathf.Clamp01(1f - p.y / (limb.r0 * 2.6f)) : 0f;
                tangent = Vector3.Lerp(tangent, Vector3.up, level).normalized;
                normal = (normal - tangent * Vector3.Dot(normal, tangent)).normalized;
                if (normal.sqrMagnitude < 0.5f) normal = TreeMath.Perpendicular(tangent);
                Vector3 binormal = Vector3.Cross(normal, tangent);
                length += Vector3.Distance(previous, p);
                previous = p;

                float radius = limb.Radius(t);
                float foot = limb.level == 0 ? Mathf.Clamp01(1f - Mathf.Max(0f, p.y) / (limb.r0 * 2.6f)) : 0f;
                foot *= foot;
                // darker where the wood disappears into the leaves, a little darker at the ground
                float inside = palm ? Mathf.Clamp01((p.y - limb.d.y + 1.4f) / 1.4f)
                    : Mathf.Clamp01((p.y - tree.crownBottom + 0.6f) / 1.8f);
                // close up every ring gets a raised lip
                if (palm && closeUp) radius *= i % 2 == 0 ? 1.09f : 0.93f;
                float ao = Mathf.Lerp(1f, 0.45f, inside);
                float ground = limb.level == 0 ? Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(p.y / 0.8f)) : 1f;
                Color color = tree.settings.barkTint * ground;
                float sway = Mathf.Pow(Mathf.Clamp01(p.y / tree.height), 1.8f);
                var wind = new Vector4(sway, limb.Bend(t), limb.phase, 0f);

                // palm: the texture holds three rings per tile, one for each ring of the trunk
                float v = palm ? t * rings / 3f : length * stretch / BarkSurfaces.Tile;
                spine?.Add(new SpineRing
                {
                    center = p, side = normal, up = binormal, radius = radius, foot = foot, v = v, wraps = wraps,
                    shade = ground
                });

                for (int j = 0; j < ring; j++)
                {
                    float a = (j % sides) / (float)sides * Mathf.PI * 2f;
                    Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    float r = radius * (1f + foot * (0.75f + 0.4f * Mathf.Max(0f, Mathf.Sin(a * 4f))));
                    Vector3 around = binormal * Mathf.Cos(a) - normal * Mathf.Sin(a);
                    mesh.Add(p + dir * r, dir, new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), ao),
                        new Vector4(wraps * j / sides, v, 0f, 0f), wind,
                        // w: the sign is the bitangent sign, the size carries the bark layer
                        new Vector4(around.x, around.y, around.z, -1f - layer));
                }
            }

            var tris = mesh.barkTriangles;
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a = start + i * ring + j, c = a + 1, d = a + ring, e = d + 1;
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    tris.Add(c); tris.Add(d); tris.Add(e);
                }

            if (palm)
            {
                CapTubeEnd(mesh, tree, limb, start, sides, false);
                CapTubeEnd(mesh, tree, limb, start + segments * ring, sides, true);
            }
        }

        /// <summary>Closes a palm tube end; the bark cap is hidden at the soil or crown junction.</summary>
        private static void CapTubeEnd(TreeMeshData mesh, TreeShape tree, Limb limb,
            int ringStart, int sides, bool end)
        {
            float t = end ? 1f : 0f;
            Vector3 center = limb.Point(t);
            float ta = Mathf.Max(0f, t - 0.02f), tb = Mathf.Min(1f, t + 0.02f);
            Vector3 tangent = (limb.Point(tb) - limb.Point(ta)).normalized;
            Vector3 normal = end ? tangent : -tangent;
            Vector3 axisU = TreeMath.Perpendicular(normal);
            Vector3 axisV = Vector3.Cross(normal, axisU).normalized;
            float radius = Mathf.Max(0.01f, limb.Radius(t));
            float sway = Mathf.Pow(Mathf.Clamp01(center.y / Mathf.Max(0.1f, tree.height)), 1.8f);
            Vector4 wind = new Vector4(sway, limb.Bend(t), limb.phase, 0f);
            Color32 colour = tree.settings.barkTint;
            float layer = (int)tree.settings.species;
            int middle = mesh.Add(center, normal, colour, new Vector4(0.5f, 0.5f, 0f, 0f),
                wind, new Vector4(axisU.x, axisU.y, axisU.z, -1f - layer));
            int first = mesh.VertexCount;
            for (int j = 0; j < sides; j++)
            {
                Vector3 p = mesh.positions[ringStart + j];
                Vector3 delta = p - center;
                Vector4 uv = new Vector4(0.5f + Vector3.Dot(delta, axisU) / (radius * 2f),
                    0.5f + Vector3.Dot(delta, axisV) / (radius * 2f), 0f, 0f);
                mesh.Add(p, normal, colour, uv, wind,
                    new Vector4(axisU.x, axisU.y, axisU.z, -1f - layer));
            }
            List<int> triangles = mesh.barkTriangles;
            for (int j = 0; j < sides; j++)
            {
                int a = middle, b = first + j, c = first + (j + 1) % sides;
                Vector3 face = Vector3.Cross(mesh.positions[b] - mesh.positions[a],
                    mesh.positions[c] - mesh.positions[a]);
                if (Vector3.Dot(face, normal) < 0f) { int swap = b; b = c; c = swap; }
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
            }
        }
    }
}
