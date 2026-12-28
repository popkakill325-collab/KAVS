using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Builds a continuous, recessed canopy heart and a dense shell of overlapping leaf cards.
    /// The heart is a smooth union of the species' leaf masses; cards are sampled on the exposed
    /// surface and in a shallow inner layer so the crown stays closed when viewed from below.
    /// </summary>
    internal static class FoliageMesher
    {
        private const float SurfaceCoverage = 1.65f;
        private const float SprigShare = 0.08f;
        private const float InnerCardShare = 0.22f;
        private const float CoreBlend = 0.42f;

        private static readonly int[,] Tetrahedra =
        {
            { 0, 5, 1, 6 }, { 0, 1, 2, 6 }, { 0, 2, 3, 6 },
            { 0, 3, 7, 6 }, { 0, 7, 4, 6 }, { 0, 4, 5, 6 }
        };

        public static void Build(TreeMeshData mesh, TreeShape tree, int triangles, TreeDetail detail)
        {
            if (triangles <= 0 || tree.puffs.Count == 0) return;

            TreeSettings settings = tree.settings;
            var rng = new TreeRandom(settings.seed).Fork(901 + (int)detail);
            TreePalette palette = TreePalette.For(settings);

            int puffCount = tree.puffs.Count;
            var bumps = new Vector4[puffCount][];
            for (int i = 0; i < puffCount; i++)
                bumps[i] = Bumps(settings, i);

            int coreTriangles = BuildCanopyHeart(mesh, tree, palette, bumps, triangles, detail);
            int cardBudget = Mathf.Max(0, triangles - coreTriangles) / 2;
            if (cardBudget == 0) return;

            int innerCards = Mathf.RoundToInt(cardBudget * InnerCardShare);
            int sprigs = Mathf.RoundToInt(cardBudget * SprigShare);
            int shellCards = Mathf.Max(0, cardBudget - innerCards - sprigs);

            int samples = detail == TreeDetail.Hero ? 384 : detail == TreeDetail.Lod0 ? 192 : 96;
            var exposed = new List<Vector3>[puffCount];
            var area = new float[puffCount];
            float totalArea = 0f;
            float totalVolume = 0f;

            for (int i = 0; i < puffCount; i++)
            {
                Puff puff = tree.puffs[i];
                exposed[i] = new List<Vector3>(samples);
                for (int k = 0; k < samples; k++)
                {
                    Vector3 direction = TreeMath.Sphere(k, samples, puff.phase * 6.2832f);
                    Vector3 point = puff.center + Vector3.Scale(direction, puff.radii) * Lump(bumps[i], direction);
                    if (Visible(tree, i, point))
                        exposed[i].Add(direction);
                }

                float radius = puff.radii.x;
                float halfHeight = puff.radii.y;
                float surface = 4.19f * (radius * radius + 2f * radius * halfHeight);
                area[i] = surface * exposed[i].Count / samples;
                totalArea += area[i];
                totalVolume += puff.radii.x * puff.radii.y * puff.radii.z;
            }

            if (totalArea <= 0f || totalVolume <= 0f) return;

            int surfaceCards = shellCards + sprigs;
            float cardSide = Mathf.Sqrt(SurfaceCoverage * totalArea / Mathf.Max(1, surfaceCards)) * settings.leafSize;
            cardSide = Mathf.Clamp(cardSide, 0.27f, 0.82f);

            // Distribute the shell by exposed surface area. The low-discrepancy sphere samples
            // keep cards evenly spread instead of producing random clumps and bald patches.
            float accumulatedArea = 0f;
            int placedShell = 0;
            int placedSprigs = 0;
            for (int i = 0; i < puffCount; i++)
            {
                accumulatedArea += area[i];
                int shellUpTo = Mathf.RoundToInt(shellCards * accumulatedArea / totalArea);
                int sprigUpTo = Mathf.RoundToInt(sprigs * accumulatedArea / totalArea);
                int count = shellUpTo - placedShell;
                int sprigCount = sprigUpTo - placedSprigs;
                placedShell = shellUpTo;
                placedSprigs = sprigUpTo;

                if (exposed[i].Count == 0) continue;

                Puff puff = tree.puffs[i];
                float start = rng.Value();
                for (int j = 0; j < count; j++)
                {
                    int pick = (int)((j + start) * exposed[i].Count / Mathf.Max(1, count)) % exposed[i].Count;
                    Vector3 direction = exposed[i][pick];
                    float lump = Lump(bumps[i], direction);
                    float radial = rng.Range(0.935f, 1.025f);
                    Vector3 position = puff.center + Vector3.Scale(direction, puff.radii) * (lump * radial);
                    float size = cardSide * rng.Range(0.76f, 1.22f);
                    Card(mesh, tree, palette, rng, puff, position, direction, size, rng.Range(0.91f, 1.02f));
                }

                for (int j = 0; j < sprigCount; j++)
                {
                    Vector3 direction = exposed[i][rng.Range(0, exposed[i].Count)];
                    float radial = rng.Range(0.975f, 1.045f);
                    Vector3 position = puff.center + Vector3.Scale(direction, puff.radii) * (Lump(bumps[i], direction) * radial);
                    float size = cardSide * rng.Range(0.42f, 0.66f);
                    Card(mesh, tree, palette, rng, puff, position, direction, size, rng.Range(0.86f, 0.96f));
                }
            }

            // A second, slightly darker layer sits just inside the outer cards. It is intentionally
            // shallow: it closes pinholes and the underside without turning the crown into a solid
            // wall of oversized cards or hiding the branches.
            for (int j = 0; j < innerCards; j++)
            {
                int puffIndex = PickByVolume(tree, rng, totalVolume);
                Puff puff = tree.puffs[puffIndex];
                Vector3 direction = rng.OnSphere();
                if (rng.Value() < 0.58f) direction.y = -Mathf.Abs(direction.y);
                else direction.y = Mathf.Abs(direction.y);

                float radial = rng.Range(0.865f, 0.945f);
                float lump = Lump(bumps[puffIndex], direction);
                Vector3 position = puff.center + Vector3.Scale(direction, puff.radii) * (lump * radial);
                float size = cardSide * rng.Range(0.66f, 0.88f);
                Card(mesh, tree, palette, rng, puff, position, direction, size, rng.Range(0.72f, 0.84f));
            }
        }

        private static int PickByVolume(TreeShape tree, TreeRandom rng, float totalVolume)
        {
            float pick = rng.Value() * totalVolume;
            for (int i = 0; i < tree.puffs.Count; i++)
            {
                Puff puff = tree.puffs[i];
                pick -= puff.radii.x * puff.radii.y * puff.radii.z;
                if (pick <= 0f) return i;
            }
            return tree.puffs.Count - 1;
        }

        /// <summary>Builds one recessed, smooth-union volume instead of a visible set of separate balls.</summary>
        private static int BuildCanopyHeart(TreeMeshData mesh, TreeShape tree, TreePalette palette,
                                            Vector4[][] bumps, int triangleBudget, TreeDetail detail)
        {
            int before = mesh.foliageTriangles.Count;
            int maxCoreTriangles = Mathf.Max(240, Mathf.RoundToInt(triangleBudget * 0.28f));
            int[] resolutions = detail == TreeDetail.Hero
                ? new[] { 30, 26, 22, 18, 14, 10, 8 }
                : detail == TreeDetail.Lod0
                    ? new[] { 20, 16, 12, 8 }
                    : new[] { 12, 8 };

            for (int attempt = 0; attempt < resolutions.Length; attempt++)
            {
                int vertexStart = mesh.VertexCount;
                int triangleStart = mesh.foliageTriangles.Count;
                BuildCanopyHeartAtResolution(mesh, tree, palette, bumps, resolutions[attempt]);

                int generated = mesh.foliageTriangles.Count - triangleStart;
                if (generated <= maxCoreTriangles)
                    return mesh.foliageTriangles.Count - before;

                RollBack(mesh, vertexStart, triangleStart);
            }

            // Preserve the leaf-card budget when an unusually fragmented crown cannot fit a
            // joined heart even at the coarsest grid. A missing heart is preferable to exceeding
            // the advertised total mesh budget and starving the visible foliage shell.
            return mesh.foliageTriangles.Count - before;
        }

        private static void BuildCanopyHeartAtResolution(TreeMeshData mesh, TreeShape tree, TreePalette palette,
                                                         Vector4[][] bumps, int resolution)
        {
            float blend = CoreBlend;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < tree.puffs.Count; i++)
            {
                Puff puff = tree.puffs[i];
                Vector3 extent = puff.radii * 1.34f + Vector3.one * blend;
                min = Vector3.Min(min, puff.center - extent);
                max = Vector3.Max(max, puff.center + extent);
            }

            Vector3 size = max - min;
            float cell = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) / resolution;
            cell = Mathf.Max(cell, 0.12f);
            int nx = Mathf.Max(2, Mathf.CeilToInt(size.x / cell));
            int ny = Mathf.Max(2, Mathf.CeilToInt(size.y / cell));
            int nz = Mathf.Max(2, Mathf.CeilToInt(size.z / cell));
            int sx = nx + 1;
            int sy = ny + 1;
            int total = sx * sy * (nz + 1);

            var positions = new Vector3[total];
            var values = new float[total];
            for (int z = 0; z <= nz; z++)
            for (int y = 0; y <= ny; y++)
            for (int x = 0; x <= nx; x++)
            {
                int index = (z * sy + y) * sx + x;
                Vector3 point = min + new Vector3(x, y, z) * cell;
                positions[index] = point;
                values[index] = CanopyField(point, tree, bumps, blend);
            }

            // Keep the solid heart slightly inside the leaf-card shell. Its surface should only
            // show through tiny gaps as a dark, continuous depth layer.
            float iso = -Mathf.Max(0.08f, cell * 0.55f);
            var edgeVertices = new Dictionary<ulong, int>(total / 2);
            int[] cube = new int[8];

            for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                int origin = (z * sy + y) * sx + x;
                cube[0] = origin;
                cube[1] = origin + 1;
                cube[2] = origin + sx + 1;
                cube[3] = origin + sx;
                cube[4] = origin + sy * sx;
                cube[5] = cube[4] + 1;
                cube[6] = cube[4] + sx + 1;
                cube[7] = cube[4] + sx;

                for (int t = 0; t < 6; t++)
                {
                    EmitTetra(mesh, tree, palette, bumps, positions, values, cube,
                        Tetrahedra[t, 0], Tetrahedra[t, 1], Tetrahedra[t, 2], Tetrahedra[t, 3],
                        iso, cell, nx, ny, edgeVertices);
                }
            }
        }

        private static void EmitTetra(TreeMeshData mesh, TreeShape tree, TreePalette palette, Vector4[][] bumps,
                                      Vector3[] positions, float[] values, int[] cube,
                                      int a, int b, int c, int d, float iso, float cell, int nx, int ny,
                                      Dictionary<ulong, int> edgeVertices)
        {
            int ia = cube[a], ib = cube[b], ic = cube[c], id = cube[d];
            int inA = -1, inB = -1, inC = -1, inD = -1;
            int outA = -1, outB = -1, outC = -1, outD = -1;
            int inside = 0, outside = 0;

            AddClass(values[ia] < iso, ia, ref inside, ref inA, ref inB, ref inC, ref inD,
                     ref outside, ref outA, ref outB, ref outC, ref outD);
            AddClass(values[ib] < iso, ib, ref inside, ref inA, ref inB, ref inC, ref inD,
                     ref outside, ref outA, ref outB, ref outC, ref outD);
            AddClass(values[ic] < iso, ic, ref inside, ref inA, ref inB, ref inC, ref inD,
                     ref outside, ref outA, ref outB, ref outC, ref outD);
            AddClass(values[id] < iso, id, ref inside, ref inA, ref inB, ref inC, ref inD,
                     ref outside, ref outA, ref outB, ref outC, ref outD);

            if (inside == 0 || inside == 4) return;

            if (inside == 1)
            {
                int p0 = EdgeVertex(mesh, tree, palette, bumps, inA, outA, iso, cell, nx, ny,
                    positions, values, edgeVertices);
                int p1 = EdgeVertex(mesh, tree, palette, bumps, inA, outB, iso, cell, nx, ny, positions, values, edgeVertices);
                int p2 = EdgeVertex(mesh, tree, palette, bumps, inA, outC, iso, cell, nx, ny, positions, values, edgeVertices);
                AddCoreTriangle(mesh, p0, p1, p2);
                return;
            }

            if (inside == 3)
            {
                int p0 = EdgeVertex(mesh, tree, palette, bumps, outA, inA, iso, cell, nx, ny, positions, values, edgeVertices);
                int p1 = EdgeVertex(mesh, tree, palette, bumps, outA, inB, iso, cell, nx, ny, positions, values, edgeVertices);
                int p2 = EdgeVertex(mesh, tree, palette, bumps, outA, inC, iso, cell, nx, ny, positions, values, edgeVertices);
                AddCoreTriangle(mesh, p0, p2, p1);
                return;
            }

            int q0 = EdgeVertex(mesh, tree, palette, bumps, inA, outA, iso, cell, nx, ny, positions, values, edgeVertices);
            int q1 = EdgeVertex(mesh, tree, palette, bumps, inA, outB, iso, cell, nx, ny, positions, values, edgeVertices);
            int q2 = EdgeVertex(mesh, tree, palette, bumps, inB, outA, iso, cell, nx, ny, positions, values, edgeVertices);
            int q3 = EdgeVertex(mesh, tree, palette, bumps, inB, outB, iso, cell, nx, ny, positions, values, edgeVertices);
            AddCoreTriangle(mesh, q0, q2, q3);
            AddCoreTriangle(mesh, q0, q3, q1);
        }

        private static void AddClass(bool isInside, int index, ref int inside, ref int inA, ref int inB,
                                     ref int inC, ref int inD, ref int outside, ref int outA, ref int outB,
                                     ref int outC, ref int outD)
        {
            if (isInside)
            {
                if (inside == 0) inA = index;
                else if (inside == 1) inB = index;
                else if (inside == 2) inC = index;
                else inD = index;
                inside++;
            }
            else
            {
                if (outside == 0) outA = index;
                else if (outside == 1) outB = index;
                else if (outside == 2) outC = index;
                else outD = index;
                outside++;
            }
        }

        private static int EdgeVertex(TreeMeshData mesh, TreeShape tree, TreePalette palette, Vector4[][] bumps,
                                      int a, int b, float iso, float cell, int nx, int ny,
                                      Vector3[] positions, float[] values, Dictionary<ulong, int> cache)
        {
            int low = Mathf.Min(a, b);
            int high = Mathf.Max(a, b);
            ulong key = ((ulong)(uint)low << 32) | (uint)high;
            if (cache.TryGetValue(key, out int known)) return known;

            float delta = values[b] - values[a];
            float t = Mathf.Abs(delta) < 0.000001f ? 0.5f : Mathf.Clamp01((iso - values[a]) / delta);
            Vector3 point = Vector3.LerpUnclamped(positions[a], positions[b], t);
            Vector3 normal = FieldNormal(point, tree, bumps, cell * 0.45f);
            int nearest = NearestPuff(point, tree, bumps, out Vector3 direction);
            Puff puff = tree.puffs[nearest];
            Shading(tree, palette, puff, point, direction, -0.12f, 0f, out _, out Color32 colour, 0.66f);
            Wind(tree, puff, point, 0.001f, out Vector4 wind);

            int index = mesh.Add(point, normal, colour, new Vector4(-1f, 0f, 0f, 0f), wind);
            cache.Add(key, index);
            return index;
        }

        private static void AddCoreTriangle(TreeMeshData mesh, int a, int b, int c)
        {
            Vector3 pa = mesh.positions[a];
            Vector3 pb = mesh.positions[b];
            Vector3 pc = mesh.positions[c];
            Vector3 normal = mesh.normals[a] + mesh.normals[b] + mesh.normals[c];
            if (Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), normal) < 0f)
            {
                int swap = b;
                b = c;
                c = swap;
            }
            mesh.foliageTriangles.Add(a);
            mesh.foliageTriangles.Add(b);
            mesh.foliageTriangles.Add(c);
        }

        private static Vector3 FieldNormal(Vector3 point, TreeShape tree, Vector4[][] bumps, float step)
        {
            float e = Mathf.Max(0.025f, step);
            float x = CanopyField(point + Vector3.right * e, tree, bumps, CoreBlend) -
                      CanopyField(point - Vector3.right * e, tree, bumps, CoreBlend);
            float y = CanopyField(point + Vector3.up * e, tree, bumps, CoreBlend) -
                      CanopyField(point - Vector3.up * e, tree, bumps, CoreBlend);
            float z = CanopyField(point + Vector3.forward * e, tree, bumps, CoreBlend) -
                      CanopyField(point - Vector3.forward * e, tree, bumps, CoreBlend);
            Vector3 normal = new Vector3(x, y, z);
            return normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
        }

        private static float CanopyField(Vector3 point, TreeShape tree, Vector4[][] bumps, float blend)
        {
            float nearest = float.MaxValue;
            float second = float.MaxValue;
            for (int i = 0; i < tree.puffs.Count; i++)
            {
                float distance = PuffDistance(point, tree.puffs[i], bumps[i]);
                if (distance < nearest)
                {
                    second = nearest;
                    nearest = distance;
                }
                else if (distance < second)
                {
                    second = distance;
                }
            }
            return second < float.MaxValue ? SmoothMin(nearest, second, blend) : nearest;
        }

        private static float PuffDistance(Vector3 point, Puff puff, Vector4[] bumps)
        {
            Vector3 q = new Vector3((point.x - puff.center.x) / puff.radii.x,
                                    (point.y - puff.center.y) / puff.radii.y,
                                    (point.z - puff.center.z) / puff.radii.z);
            float radius = q.magnitude;
            Vector3 direction = radius > 0.0001f ? q / radius : Vector3.up;
            float lump = Lump(bumps, direction);
            // Convert the radial offset back to metres along this ellipsoid direction.
            // Using the smallest radius for every direction compressed the blend zone on
            // flat Acacia/Spruce masses and made their joins behave differently from Oak.
            float radialScale = Vector3.Scale(direction, puff.radii).magnitude;
            return (radius - lump) * Mathf.Max(radialScale, 0.001f);
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / Mathf.Max(k, 0.0001f));
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }

        private static int NearestPuff(Vector3 point, TreeShape tree, Vector4[][] bumps, out Vector3 direction)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            direction = Vector3.up;
            for (int i = 0; i < tree.puffs.Count; i++)
            {
                Puff puff = tree.puffs[i];
                Vector3 q = new Vector3((point.x - puff.center.x) / puff.radii.x,
                                        (point.y - puff.center.y) / puff.radii.y,
                                        (point.z - puff.center.z) / puff.radii.z);
                float radius = q.magnitude;
                Vector3 radialDirection = radius > 0.0001f ? q / radius : Vector3.up;
                float radialScale = Vector3.Scale(radialDirection, puff.radii).magnitude;
                float distance = (radius - Lump(bumps[i], radialDirection)) * Mathf.Max(radialScale, 0.001f);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                    direction = radius > 0.0001f ? q / radius : Vector3.up;
                }
            }
            return best;
        }

        private static void RollBack(TreeMeshData mesh, int vertexStart, int triangleStart)
        {
            int vertexCount = mesh.VertexCount - vertexStart;
            if (vertexCount > 0)
            {
                mesh.positions.RemoveRange(vertexStart, vertexCount);
                mesh.normals.RemoveRange(vertexStart, vertexCount);
                mesh.colors.RemoveRange(vertexStart, vertexCount);
                mesh.uv0.RemoveRange(vertexStart, vertexCount);
                mesh.uv1.RemoveRange(vertexStart, vertexCount);
                mesh.tangents.RemoveRange(vertexStart, vertexCount);
                mesh.uv2.RemoveRange(vertexStart, vertexCount);
                mesh.uv3.RemoveRange(vertexStart, vertexCount);
            }
            int triangleCount = mesh.foliageTriangles.Count - triangleStart;
            if (triangleCount > 0) mesh.foliageTriangles.RemoveRange(triangleStart, triangleCount);
        }

        /// <summary>Seven directional bumps make each joined mass less spherical.</summary>
        private static Vector4[] Bumps(TreeSettings settings, int puff)
        {
            var rng = new TreeRandom(settings.seed).Fork(3100 + puff);
            float strength = settings.species == TreeSpecies.Spruce ? 0.52f : 1f;
            var result = new Vector4[7];
            for (int i = 0; i < result.Length; i++)
            {
                Vector3 direction = rng.OnSphere();
                result[i] = new Vector4(direction.x, direction.y, direction.z,
                    rng.Range(0.10f, 0.27f) * strength);
            }
            return result;
        }

        private static float Lump(Vector4[] bumps, Vector3 direction)
        {
            float radius = 0.94f;
            for (int i = 0; i < bumps.Length; i++)
            {
                Vector4 bump = bumps[i];
                float alignment = Mathf.Max(0f, direction.x * bump.x + direction.y * bump.y + direction.z * bump.z);
                radius += bump.w * alignment * alignment * alignment * alignment;
            }
            return radius;
        }

        private static bool Visible(TreeShape tree, int self, Vector3 point)
        {
            for (int i = 0; i < tree.puffs.Count; i++)
                if (i != self && tree.puffs[i].Distance(point) < 0.96f)
                    return false;
            return true;
        }

        private static void Shading(TreeShape tree, TreePalette palette, Puff puff, Vector3 position, Vector3 direction,
                                    float offset, float noise, out Vector3 normal, out Color32 colour, float shade)
        {
            TreeSettings settings = tree.settings;
            Vector3 local = new Vector3(direction.x / puff.radii.x,
                                        direction.y / puff.radii.y,
                                        direction.z / puff.radii.z).normalized;
            Vector3 global = (position - tree.crownCenter).normalized;
            normal = (local * 0.75f + global * 0.4f + Vector3.up * 0.15f).normalized;

            float high = Mathf.Clamp01((position.y - tree.crownBottom) / Mathf.Max(0.1f, tree.crownTop - tree.crownBottom));
            float own = Mathf.Clamp01((position.y - puff.center.y) / puff.radii.y * 0.5f + 0.5f);
            float t = Mathf.Clamp01(own * 0.78f + high * 0.42f - 0.12f +
                                    puff.tone * 0.14f * settings.colorVariation + offset + noise);
            Color value = palette.Leaf(t) * settings.leafTint * shade;
            float ao = Mathf.Lerp(0.48f, 1f, Mathf.Clamp01(own * 0.7f + high * 0.6f)) * shade;
            colour = (Color32)new Color(Mathf.Clamp01(value.r), Mathf.Clamp01(value.g),
                                        Mathf.Clamp01(value.b), Mathf.Clamp01(ao));
        }

        private static void Wind(TreeShape tree, Puff puff, Vector3 position, float flutter, out Vector4 wind)
        {
            float sway = Mathf.Pow(Mathf.Clamp01(position.y / tree.height), 1.8f);
            float bend = 0.35f + 0.35f * Mathf.Clamp01(Mathf.Sqrt(position.x * position.x + position.z * position.z) / tree.crownRadius);
            wind = new Vector4(sway, bend, puff.phase, flutter);
        }

        private static void Card(TreeMeshData mesh, TreeShape tree, TreePalette palette, TreeRandom rng,
                                 Puff puff, Vector3 position, Vector3 direction, float size, float shade)
        {
            TreeSettings settings = tree.settings;
            Shading(tree, palette, puff, position, direction, 0f, rng.Signed(0.07f),
                    out Vector3 normal, out Color32 colour, shade);
            Wind(tree, puff, position, 1f, out Vector4 wind);
            Vector4 rect = LeafAtlas.CellRect(LeafAtlas.CellOf(settings.species), rng.Range(0, LeafAtlas.Rows));

            bool needles = settings.species == TreeSpecies.Pine || settings.species == TreeSpecies.Spruce;
            float roll = needles ? rng.Signed(0.4f) :
                         settings.species == TreeSpecies.Acacia ? rng.Signed(0.55f) : rng.Value() * 6.2832f;
            float stretch = rng.Range(0.84f, 1.2f);
            float halfX = size * 0.5f * stretch;
            float halfY = size * 0.5f / stretch;
            float cosine = Mathf.Cos(roll);
            float sine = Mathf.Sin(roll);
            float mirror = rng.Value() < 0.5f ? -1f : 1f;

            float crownCenterY = (tree.crownBottom + tree.crownTop) * 0.5f;
            float crownHalfHeight = Mathf.Max(0.1f, (tree.crownTop - tree.crownBottom) * 0.5f);
            Vector4 volumeA = new Vector4(puff.center.x, puff.center.y, puff.center.z, puff.radii.x);
            Vector4 volumeB = new Vector4(puff.radii.y, crownCenterY, tree.crownRadius, crownHalfHeight);

            int first = mesh.VertexCount;
            for (int k = 0; k < 4; k++)
            {
                float x = k == 2 || k == 3 ? 1f : -1f;
                float y = k == 1 || k == 2 ? 1f : -1f;
                Vector4 uv = new Vector4(
                    rect.x + rect.z * (x * mirror * 0.5f + 0.5f),
                    rect.y + rect.w * (y * 0.5f + 0.5f),
                    x * halfX * cosine - y * halfY * sine,
                    x * halfX * sine + y * halfY * cosine);
                mesh.Add(position, normal, colour, uv, wind, default, volumeA, volumeB);
            }

            List<int> triangles = mesh.foliageTriangles;
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
            mesh.cardReach = Mathf.Max(mesh.cardReach, Mathf.Sqrt(halfX * halfX + halfY * halfY));
        }
    }
}