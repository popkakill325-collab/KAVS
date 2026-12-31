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
                        if (!Validate(mesh))
                        {
                            failures++;
                            Console.WriteLine("FAIL bark mesh " + species + " seed=" + seed + " LOD" + lod);
                        }
                        else
                        {
                            vertices += mesh.VertexCount;
                            triangles += mesh.barkTriangles.Count / 3;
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
        Console.WriteLine(failures == 0 ? "ALL OK" : "FAILED: " + failures);
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    private static bool Validate(TreeMeshData mesh)
    {
        if (mesh == null || mesh.VertexCount == 0 || mesh.barkTriangles.Count == 0 ||
            mesh.barkTriangles.Count % 3 != 0)
            return false;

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
                return false;
            if (n.sqrMagnitude < 0.9f || n.sqrMagnitude > 1.1f) return false;
        }

        for (int i = 0; i < mesh.barkTriangles.Count; i += 3)
        {
            int a = mesh.barkTriangles[i], b = mesh.barkTriangles[i + 1], c = mesh.barkTriangles[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count)
                return false;
            Vector3 face = Vector3.Cross(mesh.positions[b] - mesh.positions[a], mesh.positions[c] - mesh.positions[a]);
            if (face.sqrMagnitude <= 1e-12f) return false;
            Vector3 averageNormal = mesh.normals[a] + mesh.normals[b] + mesh.normals[c];
            if (Vector3.Dot(face, averageNormal) < -1e-6f) return false;
        }
        return true;
    }

    private static bool Finite(Vector4 v) =>
        Finite(v.x) && Finite(v.y) && Finite(v.z) && Finite(v.w);

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
