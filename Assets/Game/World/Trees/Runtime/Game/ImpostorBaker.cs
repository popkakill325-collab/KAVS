using System;
using System.Collections.Generic;
using UnityEngine;

namespace KAVS.World.Trees
{
    /// <summary>World size of the billboard that shows a baked impostor.</summary>
    [Serializable]
    public struct ImpostorFrame
    {
        public float halfWidth;
        public float yMin, yMax;
    }

    public sealed class ImpostorImage
    {
        public ImpostorFrame frame;
        public int width, height;        // Views cells in a single row
        public Color32[] albedo;         // sRGB albedo, a = coverage
        public Color32[] normalAo;       // rg = octahedral object space normal, b = leaf mask, a = occlusion
    }

    /// <summary>
    /// Offline CPU bake of 8 views from the nearest card mesh. It stores albedo and normals (not lit colour),
    /// so impostors respond to the scene sun exactly like the near LODs. No camera or render pipeline needed.
    /// </summary>
    public static class ImpostorBaker
    {
        public const int Views = 8;
        // These values are shared by runtime materials, Tree Studio previews and the impostor bake.
        public const float LeafShadowStrength = 0.36f;
        public const float CanopyVolumeShading = 0.60f;
        // Keep the bake level: the runtime shader builds an upright billboard and only yaws it around world Y.
        // A pitched bake folds horizontal depth into atlas Y, shifting each view's silhouette above/below the root.
        public const float Elevation = 0f;
        private const int Super = 2, Margin = 4;

        public static ImpostorImage Bake(TreeMeshData mesh, List<Color32[]> atlasMips, Color32[][] barkAlbedo, int barkSize, int cell = 256)
        {
            if (barkAlbedo == null || barkAlbedo.Length != TreeSettings.SpeciesCount || barkSize < 1)
                throw new ArgumentException("The complete authored bark texture set is required to bake tree impostors.");
            float radius = 0f, yMin = float.MaxValue, yMax = float.MinValue;
            float ce = Mathf.Cos(Elevation), se = Mathf.Sin(Elevation);
            for (int i = 0; i < mesh.VertexCount; i++)
            {
                Vector3 p = mesh.positions[i];
                Vector4 uv = mesh.uv0[i];
                float corner = Mathf.Sqrt(uv.z * uv.z + uv.w * uv.w);
                radius = Mathf.Max(radius, Mathf.Sqrt(p.x * p.x + p.z * p.z) + corner);
            }
            for (int v = 0; v < Views; v++)
            {
                Basis(v, out _, out _, out var up);
                for (int i = 0; i < mesh.VertexCount; i++)
                {
                    float y = Vector3.Dot(mesh.positions[i], up) + mesh.uv0[i].w;
                    yMin = Mathf.Min(yMin, y);
                    yMax = Mathf.Max(yMax, y);
                }
            }
            float grow = (float)cell / (cell - Margin * 2);
            float half = radius * grow, mid = (yMin + yMax) * 0.5f, halfY = (yMax - yMin) * 0.5f * grow;
            var image = new ImpostorImage
            {
                width = cell * Views,
                height = cell,
                albedo = new Color32[cell * Views * cell],
                normalAo = new Color32[cell * Views * cell],
                frame = new ImpostorFrame { halfWidth = half, yMin = (mid - halfY) / ce, yMax = (mid + halfY) / ce }
            };

            int n = cell * Super;
            var depth = new float[n * n];
            var colour = new Vector4[n * n];
            var normal = new Vector4[n * n];
            var leafMask = new float[n * n];
            var projected = new Vector3[mesh.VertexCount];
            for (int v = 0; v < Views; v++)
            {
                Basis(v, out var toCamera, out var right, out var up);
                for (int i = 0; i < n * n; i++) { depth[i] = float.MinValue; colour[i] = default; normal[i] = default; }
                for (int i = 0; i < projected.Length; i++)
                {
                    Vector3 p = mesh.positions[i];
                    // leaf corners live in the view plane, exactly as the vertex shader places them
                    Vector4 uv = mesh.uv0[i];
                    projected[i] = new Vector3(((Vector3.Dot(p, right) + uv.z) / half * 0.5f + 0.5f) * n,
                        ((Vector3.Dot(p, up) + uv.w - mid) / halfY * 0.5f + 0.5f) * n, Vector3.Dot(p, toCamera));
                }
                Draw(mesh, mesh.barkTriangles, false, atlasMips, barkAlbedo, barkSize, projected, depth, colour, normal, leafMask, n);
                Draw(mesh, mesh.foliageTriangles, true, atlasMips, barkAlbedo, barkSize, projected, depth, colour, normal, leafMask, n);
                Resolve(image, v, cell, colour, normal, leafMask);
            }
            return image;
        }

        /// <summary>Unit vector to two numbers in 0..1 (y is the pole).</summary>
        private static Vector2 Octahedral(Vector3 n)
        {
            float sum = Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z);
            if (sum < 1e-5f) return new Vector2(0.5f, 0.5f);
            float x = n.x / sum, z = n.z / sum;
            if (n.y < 0f)
            {
                float ox = x;
                x = (1f - Mathf.Abs(z)) * (ox >= 0f ? 1f : -1f);
                z = (1f - Mathf.Abs(ox)) * (z >= 0f ? 1f : -1f);
            }
            return new Vector2(x * 0.5f + 0.5f, z * 0.5f + 0.5f);
        }

        /// <summary>View v looks at the tree from azimuth v * 45 degrees (0 = from +Z).</summary>
        private static void Basis(int v, out Vector3 toCamera, out Vector3 right, out Vector3 up)
        {
            float a = v * Mathf.PI * 2f / Views;
            float ce = Mathf.Cos(Elevation);
            toCamera = new Vector3(Mathf.Sin(a) * ce, Mathf.Sin(Elevation), Mathf.Cos(a) * ce);
            right = Vector3.Cross(Vector3.up, -toCamera).normalized;
            up = Vector3.Cross(-toCamera, right).normalized;
        }

        private static void Draw(TreeMeshData m, List<int> tris, bool leaf, List<Color32[]> mips,
                                 Color32[][] barkAlbedo, int barkSize,
                                 Vector3[] pr, float[] depth, Vector4[] colour, Vector4[] normal, float[] leafMask, int n)
        {
            for (int t = 0; t < tris.Count; t += 3)
            {
                int ia = tris[t], ib = tris[t + 1], ic = tris[t + 2];
                Vector3 a = pr[ia], b = pr[ib], c = pr[ic];
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (Mathf.Abs(area) < 1e-5f) continue;
                Vector4 ua = m.uv0[ia], ub = m.uv0[ib], uc = m.uv0[ic];
                float texels = Mathf.Abs((ub.x - ua.x) * (uc.y - ua.y) - (ub.y - ua.y) * (uc.x - ua.x)) * LeafAtlas.Width * LeafAtlas.Height;
                int level = Mathf.Clamp(Mathf.FloorToInt(0.5f * Mathf.Log(Mathf.Max(1f, texels / Mathf.Abs(area)), 2f)), 0, 4);
                var pixels = mips[level];
                int tw = LeafAtlas.Width >> level, th = LeafAtlas.Height >> level;

                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
                int x1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
                int y1 = Mathf.Min(n - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float l0 = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area;
                        float l1 = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area;
                        float l2 = 1f - l0 - l1;
                        if (l0 < 0f || l1 < 0f || l2 < 0f) continue;
                        float z = a.z * l0 + b.z * l1 + c.z * l2;
                        int k = y * n + x;
                        if (z <= depth[k]) continue;
                        Color32 tex = new Color32(204, 204, 204, 255);   // solid leaves: neutral shade
                        Color32 barkColour = new Color32(255, 255, 255, 255);
                        if (!leaf)
                        {
                            float u = ua.x * l0 + ub.x * l1 + uc.x * l2, w = ua.y * l0 + ub.y * l1 + uc.y * l2;
                            u -= Mathf.Floor(u);
                            w -= Mathf.Floor(w);
                            int layerIndex = Mathf.Clamp(Mathf.RoundToInt(-m.tangents[ia].w) - 1, 0, barkAlbedo.Length - 1);
                            int pixel = Mathf.Clamp((int)(w * barkSize), 0, barkSize - 1) * barkSize
                                      + Mathf.Clamp((int)(u * barkSize), 0, barkSize - 1);
                            barkColour = barkAlbedo[layerIndex][pixel];
                        }
                        if (leaf && ua.x >= 0f)   // palm leaflets are solid, uv.x = -1
                        {
                            float u = ua.x * l0 + ub.x * l1 + uc.x * l2, w = ua.y * l0 + ub.y * l1 + uc.y * l2;
                            tex = pixels[Mathf.Clamp((int)(w * th), 0, th - 1) * tw + Mathf.Clamp((int)(u * tw), 0, tw - 1)];
                            if (tex.a / 255f < LeafAtlas.Cutoff) continue;
                        }
                        depth[k] = z;
                        Color32 ca = m.colors[ia], cb = m.colors[ib], cc = m.colors[ic];
                        const float leafScale = LeafAtlas.ShadeScale / (255f * 255f);
                        leafMask[k] = leaf ? 1f : 0f;
                        if (leaf)
                        {
                            colour[k] = new Vector4(
                                Mathf.Clamp01((ca.r * l0 + cb.r * l1 + cc.r * l2) * tex.r * leafScale),
                                Mathf.Clamp01((ca.g * l0 + cb.g * l1 + cc.g * l2) * tex.r * leafScale),
                                Mathf.Clamp01((ca.b * l0 + cb.b * l1 + cc.b * l2) * tex.r * leafScale), 1f);
                        }
                        else
                        {
                            colour[k] = new Vector4(
                                Mathf.Clamp01((ca.r * l0 + cb.r * l1 + cc.r * l2) * barkColour.r / 65025f),
                                Mathf.Clamp01((ca.g * l0 + cb.g * l1 + cc.g * l2) * barkColour.g / 65025f),
                                Mathf.Clamp01((ca.b * l0 + cb.b * l1 + cc.b * l2) * barkColour.b / 65025f), 1f);
                        }
                        Vector3 nn = (m.normals[ia] * l0 + m.normals[ib] * l1 + m.normals[ic] * l2).normalized;
                        // The live card shader shades from the common crown envelope. Bake the same
                        // normal into the impostor atlas, otherwise LOD cross-fade changes the light
                        // direction at the same time as it changes representation.
                        if (leaf && m.uv2[ia].w > 0.001f)
                            nn = CanopyNormalOS(m.positions[ia], m.uv2[ia], nn);
                        // Preserve the trunk's geometric canopy AO in the far impostor as well.
                        // Bark maps contain no baked AO; smoothness remains a single distant-LOD material value.
                        float detail = (ca.a * l0 + cb.a * l1 + cc.a * l2) / 255f;
                        normal[k] = new Vector4(nn.x, nn.y, nn.z, detail);
                    }
            }
        }

        private static Vector3 CanopyNormalOS(Vector3 cardCentreOS, Vector4 crownVolume, Vector3 fallbackNormalOS)
        {
            Vector3 crownCentreOS = new Vector3(0f, crownVolume.x, 0f);
            Vector3 radii = new Vector3(
                Mathf.Max(crownVolume.y, 0.001f),
                Mathf.Max(crownVolume.z, 0.001f),
                Mathf.Max(crownVolume.y, 0.001f));
            Vector3 delta = cardCentreOS - crownCentreOS;
            Vector3 gradientOS = new Vector3(
                delta.x / (radii.x * radii.x),
                delta.y / (radii.y * radii.y),
                delta.z / (radii.z * radii.z));
            Vector3 crownNormalOS = gradientOS.sqrMagnitude > 0.000001f
                ? gradientOS.normalized
                : Vector3.up;
            return Vector3.Lerp(fallbackNormalOS, crownNormalOS, CanopyVolumeShading).normalized;
        }

        private static void Resolve(ImpostorImage image, int view, int cell, Vector4[] colour, Vector4[] normal, float[] leafMask)
        {
            int n = cell * Super;
            var rgb = new Vector4[cell * cell];
            var nrm = new Vector4[cell * cell];
            var cover = new float[cell * cell];
            var leafiness = new float[cell * cell];
            var known = new bool[cell * cell];
            for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    float r = 0f, g = 0f, b = 0f, nx = 0f, ny = 0f, nz = 0f, ao = 0f, lf = 0f;
                    int hit = 0;
                    for (int sy = 0; sy < Super; sy++)
                        for (int sx = 0; sx < Super; sx++)
                        {
                            int k = (y * Super + sy) * n + x * Super + sx;
                            if (colour[k].w < 0.5f) continue;
                            r += colour[k].x; g += colour[k].y; b += colour[k].z;
                            nx += normal[k].x; ny += normal[k].y; nz += normal[k].z; ao += normal[k].w;
                            lf += leafMask[k];
                            hit++;
                        }
                    int i = y * cell + x;
                    cover[i] = (float)hit / (Super * Super);
                    if (hit == 0) continue;
                    known[i] = true;
                    rgb[i] = new Vector4(r / hit, g / hit, b / hit, 0f);
                    nrm[i] = new Vector4(nx / hit, ny / hit, nz / hit, ao / hit);
                    leafiness[i] = lf / hit;
                }
            // dilate into the background so bilinear filtering and mips never pull in black
            for (int pass = 0; pass < 8; pass++)
            {
                var next = (bool[])known.Clone();
                for (int y = 1; y < cell - 1; y++)
                    for (int x = 1; x < cell - 1; x++)
                    {
                        int i = y * cell + x;
                        if (known[i]) continue;
                        int from = known[i - 1] ? i - 1 : known[i + 1] ? i + 1 : known[i - cell] ? i - cell : known[i + cell] ? i + cell : -1;
                        if (from < 0) continue;
                        rgb[i] = rgb[from];
                        nrm[i] = nrm[from];
                        leafiness[i] = leafiness[from];
                        next[i] = true;
                    }
                known = next;
            }
            for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    int i = y * cell + x, o = y * image.width + view * cell + x;
                    Vector3 v = new Vector3(nrm[i].x, nrm[i].y, nrm[i].z).normalized;
                    image.albedo[o] = new Color(rgb[i].x, rgb[i].y, rgb[i].z, cover[i]);
                    Vector2 oct = Octahedral(v);
                    image.normalAo[o] = new Color(oct.x, oct.y, leafiness[i], nrm[i].w);
                }
        }
    }
}
