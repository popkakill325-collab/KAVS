using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>Unit solids of 8, 20 or 80 triangles.</summary>
    internal static class Solid
    {
        public static void Get(int triangles, out List<Vector3> points, out List<int> faces)
        {
            if (triangles == 8)
            {
                points = new List<Vector3>
                {
                    Vector3.right, -Vector3.right, Vector3.up, Vector3.down, new Vector3(0, 0, 1), new Vector3(0, 0, -1)
                };
                faces = new List<int> { 0,2,4, 4,2,1, 1,2,5, 5,2,0, 0,4,3, 4,1,3, 1,5,3, 5,0,3 };
                return;
            }
            const float t = 1.618034f;
            points = new List<Vector3>
            {
                new Vector3(-1,t,0), new Vector3(1,t,0), new Vector3(-1,-t,0), new Vector3(1,-t,0),
                new Vector3(0,-1,t), new Vector3(0,1,t), new Vector3(0,-1,-t), new Vector3(0,1,-t),
                new Vector3(t,0,-1), new Vector3(t,0,1), new Vector3(-t,0,-1), new Vector3(-t,0,1)
            };
            for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
            faces = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            if (triangles == 20) return;

            var middles = new Dictionary<int, int>();
            var fine = new List<int>(240);
            for (int i = 0; i < faces.Count; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                int ab = Middle(points, middles, a, b), bc = Middle(points, middles, b, c), ca = Middle(points, middles, c, a);
                fine.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = fine;
        }

        private static int Middle(List<Vector3> points, Dictionary<int, int> known, int a, int b)
        {
            int key = a < b ? a * 64 + b : b * 64 + a;
            if (!known.TryGetValue(key, out int m))
            {
                m = points.Count;
                points.Add((points[a] + points[b]).normalized);
                known[key] = m;
            }
            return m;
        }
    }
}
