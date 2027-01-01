using System;
using UnityEngine;
using KAVS.World.Trees;

public static class Program
{
    private static int failures;

    public static void Main()
    {
        int cases = 0;
        int limbs = 0;
        int links = 0;
        int[] minimumWoodyBranches = { 7, 5, 7, 14, 9, 6, 0 };
        int[] seeds = { -1337, -1, 0, 1, 7, 42, 1337, 516633, 20261231, 2147483, 73, 991 };

        for (int speciesIndex = 0; speciesIndex < TreeSettings.SpeciesCount; speciesIndex++)
        {
            TreeSpecies species = (TreeSpecies)speciesIndex;
            foreach (int seed in seeds)
            {
                cases++;
                try
                {
                    var settings = TreeSettings.Default(species, seed);
                    TreeShape first = ShapeBuilder.Build(settings);
                    TreeShape second = ShapeBuilder.Build(settings);
                    bool valid = Validate(first) &&
                                 first.limbs.Count - 1 >= minimumWoodyBranches[speciesIndex] &&
                                 SameShape(first, second);
                    if (!valid)
                    {
                        failures++;
                        Console.WriteLine("FAIL " + species + " seed=" + seed + " hierarchy/determinism");
                    }
                    else
                    {
                        limbs += first.limbs.Count;
                        links += Math.Max(0, first.limbs.Count - 1);
                    }
                }
                catch (Exception exception)
                {
                    failures++;
                    Console.WriteLine("FAIL " + species + " seed=" + seed + " " + exception);
                }
            }
        }

        Console.WriteLine("Tree shape hierarchy cases=" + cases +
                          " limbs=" + limbs + " parentLinks=" + links +
                          " minimumWoodyBranches=[" + string.Join(",", minimumWoodyBranches) + "]");
        Console.WriteLine(failures == 0 ? "ALL OK" : "FAILED: " + failures);
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    private static bool Validate(TreeShape tree)
    {
        if (tree == null || tree.limbs.Count == 0) return false;
        Limb trunk = tree.limbs[0];
        if (trunk == null || trunk.level != 0 || trunk.parentIndex != -1) return false;

        for (int i = 1; i < tree.limbs.Count; i++)
        {
            Limb limb = tree.limbs[i];
            if (limb == null || limb.parentIndex < 0 || limb.parentIndex >= i) return false;
            if (limb.level != tree.limbs[limb.parentIndex].level + 1) return false;
            if (float.IsNaN(limb.parentT) || float.IsInfinity(limb.parentT) ||
                limb.parentT < 0f || limb.parentT > 1f) return false;
            if (Vector3.Distance(limb.a, tree.limbs[limb.parentIndex].Point(limb.parentT)) > 0.001f)
                return false;
            if (!Finite(limb.r0) || !Finite(limb.r1) || limb.r0 <= 0f ||
                limb.r1 <= 0f || limb.r1 > limb.r0)
                return false;

            // Every child curve must advance along its own start-to-end chord. Lateral
            // curvature is allowed, but a branch must not reverse along the chord and hook
            // back toward its attachment (the previous rise-clamped handles did this for
            // branches whose target mass sat below the attachment).
            Vector3 chord = limb.d - limb.a;
            float chordLengthSq = chord.sqrMagnitude;
            if (chordLengthSq > 1e-8f)
            {
                float previous = 0f;
                for (int sample = 1; sample <= 20; sample++)
                {
                    float t = sample / 20f;
                    float progress = Vector3.Dot(limb.Point(t) - limb.a, chord) / chordLengthSq;
                    if (progress + 1e-4f < previous || progress < -1e-4f || progress > 1.0001f)
                        return false;
                    previous = progress;
                }
            }
        }
        return true;
    }

    private static bool SameShape(TreeShape a, TreeShape b)
    {
        if (a.limbs.Count != b.limbs.Count || a.puffs.Count != b.puffs.Count ||
            a.fronds.Count != b.fronds.Count || a.nuts.Count != b.nuts.Count)
            return false;

        for (int i = 0; i < a.limbs.Count; i++)
        {
            Limb x = a.limbs[i], y = b.limbs[i];
            if (x.parentIndex != y.parentIndex || !Near(x.parentT, y.parentT) ||
                !Near(x.a, y.a) || !Near(x.b, y.b) || !Near(x.c, y.c) || !Near(x.d, y.d) ||
                !Near(x.r0, y.r0) || !Near(x.r1, y.r1))
                return false;
        }
        return true;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Near(float a, float b) => Math.Abs(a - b) <= 1e-6f;
    private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= 1e-12f;
}
