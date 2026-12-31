using System;
using UnityEngine;
using KAVS.World.Trees;

namespace KAVS.World.Trees
{
    public enum TreeDetail { Lod0, Lod1, Lod2 }
}

public static class Program
{
    private static int failures;

    public static void Main()
    {
        int cases = 0;
        int vertices = 0;
        int triangles = 0;
        int[] lodTriangles = new int[3];
        int[] lodMax = { 5600, 2500, 700 };
        int[] seeds = { -1337, -1, 0, 1, 7, 42, 1337, 516633, 20261231, 2147483, 73, 991 };

        for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
        {
            TreeSpecies species = (TreeSpecies)speciesIndex;
            foreach (int seed in seeds)
            {
                TreeShape shape;
                try
                {
                    shape = ShapeBuilder.Build(TreeSettings.Default(species, seed));
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.WriteLine("FAIL shape " + species + " seed=" + seed + " " + exception);
                    continue;
                }

                for (int lod = 0; lod < 3; lod++)
                {
                    cases++;
                    var mesh = new TreeMeshData();
                    try
                    {
                        BarkMesher.Build(mesh, shape, (TreeDetail)lod);
                        if (!Validate(mesh, out string reason))
                        {
                            failures++;
                            Console.WriteLine("FAIL bark mesh " + species + " seed=" + seed + " LOD" + lod + " " + reason);
                        }
                        else
                        {
                            int barkTriangles = mesh.barkTriangles.Count / 3;
                            if (barkTriangles > lodMax[lod])
                            {
                                failures++;
                                Console.WriteLine("FAIL bark exceeds whole-tree budget " + species +
                                    " seed=" + seed + " LOD" + lod + " bark=" + barkTriangles +
                                    " max=" + lodMax[lod]);
                            }
                            vertices += mesh.VertexCount;
                            triangles += barkTriangles;
                            lodTriangles[lod] += barkTriangles;
                        }
                    }
                    catch (Exception exception)
                    {
                        failures++;
                        Console.WriteLine("FAIL bark mesh " + species + " seed=" + seed + " LOD" + lod + " " + exception);
                    }
                }
            }
        }

        Console.WriteLine("Bark mesh cases=" + cases + " vertices=" + vertices + " triangles=" + triangles);
        for (int lod = 0; lod < 3; lod++)
            Console.WriteLine("LOD" + lod + " bark triangles total=" + lodTriangles[lod] +
                " average=" + (lodTriangles[lod] / (TreeSettings.SpeciesCount * seeds.Length)));
        Console.WriteLine(failures == 0 ? "ALL OK" : "FAILED: " + failures);
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    private static bool Validate(TreeMeshData mesh, out string reason)
    {
        reason = string.Empty;
        if (mesh == null || mesh.VertexCount == 0 || mesh.barkTriangles.Count == 0 ||
            mesh.barkTriangles.Count % 3 != 0)
        { reason = "empty or malformed mesh buffers"; return false; }

        int count = mesh.VertexCount;
        if (mesh.normals.Count != count || mesh.colors.Count != count ||
            mesh.uv0.Count != count || mesh.uv1.Count != count ||
            mesh.uv2.Count != count || mesh.tangents.Count != count)
            return false;

        for (int i = 0; i < count; i++)
        {
            Vector3 p = mesh.positions[i], n = mesh.normals[i];
            if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z) ||
                !Finite(n.x) || !Finite(n.y) || !Finite(n.z) ||
                !Finite(mesh.uv0[i]) || !Finite(mesh.uv1[i]) ||
                !Finite(mesh.uv2[i]) || !Finite(mesh.tangents[i]))
            { reason = "non-finite vertex attribute at " + i; return false; }
            if (n.sqrMagnitude < 0.9f || n.sqrMagnitude > 1.1f)
            { reason = "invalid normal length at " + i + " len2=" + n.sqrMagnitude; return false; }
        }

        for (int i = 0; i < mesh.barkTriangles.Count; i += 3)
        {
            int a = mesh.barkTriangles[i], b = mesh.barkTriangles[i + 1], c = mesh.barkTriangles[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count)
            { reason = "triangle index out of range at triangle " + (i / 3); return false; }
            Vector3 face = Vector3.Cross(mesh.positions[b] - mesh.positions[a], mesh.positions[c] - mesh.positions[a]);
            if (face.sqrMagnitude <= 1e-12f)
            { reason = "degenerate triangle " + (i / 3); return false; }
            Vector3 averageNormal = mesh.normals[a] + mesh.normals[b] + mesh.normals[c];
            if (Vector3.Dot(face, averageNormal) < -1e-6f)
            { reason = "triangle winding disagrees with vertex normals at " + (i / 3); return false; }
        }
        return ValidateClosedSurface(mesh, out reason);
    }

    private readonly struct PointKey : IEquatable<PointKey>
    {
        private readonly long x, y, z;
        public PointKey(Vector3 p)
        {
            x = (long)Math.Round(p.x * 10000.0);
            y = (long)Math.Round(p.y * 10000.0);
            z = (long)Math.Round(p.z * 10000.0);
        }
        public bool Equals(PointKey other) => x == other.x && y == other.y && z == other.z;
        public override bool Equals(object obj) => obj is PointKey other && Equals(other);
        public override int GetHashCode() => unchecked((int)(x * 73856093L ^ y * 19349663L ^ z * 83492791L));
        public int CompareTo(PointKey other)
        {
            if (x != other.x) return x < other.x ? -1 : 1;
            if (y != other.y) return y < other.y ? -1 : 1;
            if (z != other.z) return z < other.z ? -1 : 1;
            return 0;
        }
    }

    private readonly struct EdgeKey : IEquatable<EdgeKey>
    {
        private readonly PointKey a, b;
        public EdgeKey(PointKey p, PointKey q)
        {
            if (p.CompareTo(q) <= 0) { a = p; b = q; }
            else { a = q; b = p; }
        }
        public bool Equals(EdgeKey other) => a.Equals(other.a) && b.Equals(other.b);
        public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);
        public override int GetHashCode() => unchecked(a.GetHashCode() * 397 ^ b.GetHashCode());
    }

    private static bool ValidateClosedSurface(TreeMeshData mesh, out string reason)
    {
        reason = string.Empty;
        var edges = new System.Collections.Generic.Dictionary<EdgeKey, int>(mesh.barkTriangles.Count);
        var orientation = new System.Collections.Generic.Dictionary<EdgeKey, int>(mesh.barkTriangles.Count);
        for (int i = 0; i < mesh.barkTriangles.Count; i += 3)
        {
            PointKey a = new PointKey(mesh.positions[mesh.barkTriangles[i]]);
            PointKey b = new PointKey(mesh.positions[mesh.barkTriangles[i + 1]]);
            PointKey c = new PointKey(mesh.positions[mesh.barkTriangles[i + 2]]);
            AddEdge(edges, orientation, a, b);
            AddEdge(edges, orientation, b, c);
            AddEdge(edges, orientation, c, a);
        }

        int open = 0, overused = 0, inconsistent = 0;
        foreach (var edge in edges)
        {
            if (edge.Value < 2) open++;
            else if (edge.Value > 2) overused++;
            if (orientation[edge.Key] != 0) inconsistent++;
        }
        if (open != 0 || overused != 0 || inconsistent != 0 || edges.Count == 0)
        {
            reason = "topology open=" + open + " overused=" + overused +
                " inconsistent winding=" + inconsistent + " edges=" + edges.Count;
            return false;
        }
        return true;
    }

    private static void AddEdge(System.Collections.Generic.Dictionary<EdgeKey, int> edges,
        System.Collections.Generic.Dictionary<EdgeKey, int> orientation, PointKey a, PointKey b)
    {
        var key = new EdgeKey(a, b);
        edges.TryGetValue(key, out int count);
        edges[key] = count + 1;
        orientation.TryGetValue(key, out int balance);
        orientation[key] = balance + (a.CompareTo(b) < 0 ? 1 : -1);
    }

    private static bool Finite(Vector4 v) =>
        Finite(v.x) && Finite(v.y) && Finite(v.z) && Finite(v.w);

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
