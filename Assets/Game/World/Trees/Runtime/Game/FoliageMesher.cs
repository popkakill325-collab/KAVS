using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>
    /// Builds a volumetric canopy from large, camera-facing foliage cards.
    /// Cards are distributed through each leaf mass, not just pasted onto its surface.
    /// A smaller surface pass preserves the outer silhouette while the volume pass fills the
    /// interior so the crown remains leafy when viewed from below or from inside.
    /// </summary>
    internal static class FoliageMesher
    {
        private const float OuterCardShare = 0.38f;
        private const float BaseCardSize = 1.85f;
        private const int HeroSurfaceSamples = 512;
        private const int Lod0SurfaceSamples = 256;
        private const int Lod1SurfaceSamples = 128;

        public static void Build(TreeMeshData mesh, TreeShape tree, int triangles, TreeDetail detail)
        {
            if (triangles < 2 || tree.puffs.Count == 0) return;

            TreeSettings settings = tree.settings;
            var rng = new TreeRandom(settings.seed).Fork(901 + (int)detail);
            TreePalette palette = TreePalette.For(settings);

            int puffCount = tree.puffs.Count;
            var bumps = new Vector4[puffCount][];
            for (int i = 0; i < puffCount; i++)
                bumps[i] = Bumps(settings, i);

            int cardCount = triangles / 2;
            if (cardCount == 0) return;

            int outerCards = Mathf.RoundToInt(cardCount * OuterCardShare);
            int volumeCards = cardCount - outerCards;

            var exposed = new List<Vector3>[puffCount];
            var surfaceArea = new float[puffCount];
            var volume = new float[puffCount];
            float totalSurfaceArea = 0f;
            float totalVolume = 0f;
            int samples = detail == TreeDetail.Hero ? HeroSurfaceSamples :
                          detail == TreeDetail.Lod0 ? Lod0SurfaceSamples :
                          detail == TreeDetail.Lod1 ? Lod1SurfaceSamples :
                          detail == TreeDetail.Lod2 ? 96 : 64;

            // Cache exposed directions once. The shell pass uses a deterministic spherical
            // distribution, avoiding random clumps and holes along the visible crown outline.
            for (int i = 0; i < puffCount; i++)
            {
                Puff puff = tree.puffs[i];
                exposed[i] = new List<Vector3>(samples);

                for (int k = 0; k < samples; k++)
                {
                    Vector3 direction = TreeMath.Sphere(k, samples, puff.phase * 6.2832f);
                    Vector3 point = puff.center +
                                    Vector3.Scale(direction, puff.radii) * Lump(bumps[i], direction);
                    if (Visible(tree, i, point))
                        exposed[i].Add(direction);
                }

                float radius = puff.radii.x;
                float halfHeight = puff.radii.y;
                float ellipsoidArea = 4.19f * (radius * radius + 2f * radius * halfHeight);
                surfaceArea[i] = ellipsoidArea * exposed[i].Count / samples;
                volume[i] = Mathf.Max(0.001f, puff.radii.x * puff.radii.y * puff.radii.z);
                totalSurfaceArea += surfaceArea[i];
                totalVolume += volume[i];
            }

            // Card size is a world-space artistic scale, intentionally independent of card count
            // and canopy surface area. At default settings a card is close to player height.
            float cardSide = Mathf.Clamp(BaseCardSize * settings.leafSize, 1.15f, 2.45f);

            BuildOuterLayer(mesh, tree, palette, rng, bumps, exposed, surfaceArea,
                            totalSurfaceArea, outerCards, cardSide);

            BuildVolumeLayer(mesh, tree, palette, rng, bumps, volume,
                             totalVolume, volumeCards, cardSide);
        }

        private static void BuildOuterLayer(TreeMeshData mesh, TreeShape tree, TreePalette palette,
                                            TreeRandom rng, Vector4[][] bumps, List<Vector3>[] exposed,
                                            float[] surfaceArea, float totalArea, int cardCount, float cardSide)
        {
            if (cardCount <= 0 || totalArea <= 0.0001f) return;

            float accumulatedArea = 0f;
            int placed = 0;
            for (int i = 0; i < tree.puffs.Count; i++)
            {
                accumulatedArea += surfaceArea[i];
                int upTo = Mathf.RoundToInt(cardCount * accumulatedArea / totalArea);
                int count = upTo - placed;
                placed = upTo;

                if (count <= 0 || exposed[i].Count == 0) continue;

                Puff puff = tree.puffs[i];
                float start = rng.Value();
                for (int j = 0; j < count; j++)
                {
                    int pick = (int)((j + start) * exposed[i].Count / count) % exposed[i].Count;
                    Vector3 direction = exposed[i][pick];
                    float radial = rng.Range(0.98f, 1.10f);
                    Vector3 position = puff.center +
                        Vector3.Scale(direction, puff.radii) * (Lump(bumps[i], direction) * radial);

                    float size = cardSide * rng.Range(0.84f, 1.18f);
                    Card(mesh, tree, palette, rng, puff, position, direction,
                         size, rng.Range(0.94f, 1.04f));
                }
            }
        }

        private static void BuildVolumeLayer(TreeMeshData mesh, TreeShape tree, TreePalette palette,
                                             TreeRandom rng, Vector4[][] bumps, float[] volume,
                                             float totalVolume, int cardCount, float cardSide)
        {
            if (cardCount <= 0 || totalVolume <= 0.0001f) return;

            // Uniform volume sampling (r = cube-root(random)) fills the whole mass instead of
            // concentrating cards on a thin shell. The high card count and player-scale cards
            // make the overlapping layers read as foliage from every direction, including inside.
            for (int i = 0; i < cardCount; i++)
            {
                int puffIndex = PickByVolume(volume, totalVolume, rng);
                Puff puff = tree.puffs[puffIndex];
                Vector3 direction = rng.OnSphere();
                float radial = Mathf.Pow(Mathf.Max(0.000001f, rng.Value()), 1f / 3f);
                radial *= rng.Range(0.88f, 1.04f);

                Vector3 position = puff.center +
                    Vector3.Scale(direction, puff.radii) * (Lump(bumps[puffIndex], direction) * radial);
                float size = cardSide * rng.Range(0.82f, 1.18f);
                float shade = Mathf.Lerp(0.86f, 0.99f, radial) * rng.Range(0.96f, 1.02f);

                Card(mesh, tree, palette, rng, puff, position, direction, size, shade);
            }
        }

        private static int PickByVolume(float[] volumes, float totalVolume, TreeRandom rng)
        {
            float pick = rng.Value() * totalVolume;
            for (int i = 0; i < volumes.Length; i++)
            {
                pick -= volumes[i];
                if (pick <= 0f) return i;
            }
            return volumes.Length - 1;
        }

        /// <summary>Seven broad directional bumps keep each mass organic rather than spherical.</summary>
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
                float alignment = Mathf.Max(0f,
                    direction.x * bump.x + direction.y * bump.y + direction.z * bump.z);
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

        private static void Shading(TreeShape tree, TreePalette palette, Puff puff, Vector3 position,
                                    Vector3 direction, float offset, float noise,
                                    out Vector3 normal, out Color32 colour, float shade)
        {
            TreeSettings settings = tree.settings;
            Vector3 local = new Vector3(direction.x / puff.radii.x,
                                        direction.y / puff.radii.y,
                                        direction.z / puff.radii.z).normalized;
            Vector3 global = (position - tree.crownCenter).normalized;
            normal = (local * 0.75f + global * 0.4f + Vector3.up * 0.15f).normalized;

            float high = Mathf.Clamp01((position.y - tree.crownBottom) /
                                       Mathf.Max(0.1f, tree.crownTop - tree.crownBottom));
            float own = Mathf.Clamp01((position.y - puff.center.y) / puff.radii.y * 0.5f + 0.5f);
            float t = Mathf.Clamp01(own * 0.78f + high * 0.42f - 0.12f +
                                    puff.tone * 0.14f * settings.colorVariation + offset + noise);
            Color value = palette.Leaf(t) * settings.leafTint * shade;
            float ao = Mathf.Lerp(0.48f, 1f,
                Mathf.Clamp01(own * 0.7f + high * 0.6f)) * shade;
            colour = (Color32)new Color(Mathf.Clamp01(value.r), Mathf.Clamp01(value.g),
                                        Mathf.Clamp01(value.b), Mathf.Clamp01(ao));
        }

        private static void Wind(TreeShape tree, Puff puff, Vector3 position, float flutter, out Vector4 wind)
        {
            float sway = Mathf.Pow(Mathf.Clamp01(position.y / tree.height), 1.8f);
            float bend = 0.35f + 0.35f * Mathf.Clamp01(
                Mathf.Sqrt(position.x * position.x + position.z * position.z) / tree.crownRadius);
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
