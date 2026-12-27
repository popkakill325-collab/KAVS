using UnityEngine;
using KAVS.World.Trees;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>
    /// Typed adapter from the tree generator's trunk description to the chopping geometry.
    /// Both packages share an explicit data contract; no reflection or string-based field lookup.
    /// </summary>
    public sealed class TreeLink
    {
        public string species;
        public float height, trunkRadius, crownRadius;
        public Vector3 crownCenter;
        public TrunkRing[] spine;
        public Color bark, foliageA, foliageB;

        public static TreeLink Read(GameObject tree)
        {
            if (tree == null) return null;
            var source = tree.GetComponent<KAVSTreeInfo>();
            if (source == null) return null;

            if (source.contract != KAVSTreeInfo.ContractVersion)
            {
                Debug.LogWarning(
                    "KAVS Tree Chopping: tree data contract mismatch. Rebuild the KAVS Tree Kit before chopping.",
                    tree);
                return null;
            }

            KAVSTreeData data = source.data;
            if (data == null || data.spine == null || data.spine.Length < 2)
                return null;

            var link = new TreeLink
            {
                species = data.species,
                height = data.height,
                trunkRadius = data.trunkRadius,
                crownRadius = data.crownRadius,
                crownCenter = data.crownCenter,
                bark = data.bark,
                foliageA = data.foliageA,
                foliageB = data.foliageB,
                spine = new TrunkRing[data.spine.Length]
            };

            for (int i = 0; i < data.spine.Length; i++)
            {
                var ring = data.spine[i];
                link.spine[i] = new TrunkRing
                {
                    center = ring.center,
                    side = ring.side,
                    up = ring.up,
                    radius = ring.radius,
                    foot = ring.foot,
                    v = ring.v,
                    wraps = ring.wraps,
                    shade = ring.shade
                };
            }

            return link;
        }

        public float DistanceAtHeight(float y)
        {
            float run = 0f;
            for (int i = 1; i < spine.Length; i++)
            {
                Vector3 a = spine[i - 1].center, b = spine[i].center;
                float step = Vector3.Distance(a, b);
                if (b.y >= y && b.y > a.y)
                    return run + step * Mathf.Clamp01((y - a.y) / (b.y - a.y));
                run += step;
            }

            return run;
        }

        public float LogEnd(float from, float wanted)
        {
            float run = 0f, end = from;
            for (int i = 1; i < spine.Length; i++)
            {
                run += Vector3.Distance(spine[i - 1].center, spine[i].center);
                if (run <= from) continue;
                if (spine[i].radius < trunkRadius * 0.4f) break;
                end = run;
                if (run >= from + wanted) return from + wanted;
            }

            return end;
        }

        public TrunkRing At(float distance)
        {
            float run = 0f;
            for (int i = 1; i < spine.Length; i++)
            {
                float step = Vector3.Distance(spine[i - 1].center, spine[i].center);
                if (step > 1e-5f && run + step >= distance)
                    return Lerp(spine[i - 1], spine[i], Mathf.Clamp01((distance - run) / step));
                run += step;
            }

            return spine[spine.Length - 1];
        }

        public System.Collections.Generic.List<TrunkRing> Span(float from, float to)
        {
            var list = new System.Collections.Generic.List<TrunkRing> { At(from) };
            float run = 0f;
            for (int i = 1; i < spine.Length; i++)
            {
                run += Vector3.Distance(spine[i - 1].center, spine[i].center);
                if (run > from + 1e-3f && run < to - 1e-3f) list.Add(spine[i]);
            }

            list.Add(At(to));
            return list;
        }

        private static TrunkRing Lerp(TrunkRing a, TrunkRing b, float t)
        {
            return new TrunkRing
            {
                center = Vector3.Lerp(a.center, b.center, t),
                side = Vector3.Lerp(a.side, b.side, t).normalized,
                up = Vector3.Lerp(a.up, b.up, t).normalized,
                radius = Mathf.Lerp(a.radius, b.radius, t),
                foot = Mathf.Lerp(a.foot, b.foot, t),
                v = Mathf.Lerp(a.v, b.v, t),
                wraps = a.wraps,
                shade = Mathf.Lerp(a.shade, b.shade, t)
            };
        }
    }

    public struct TrunkRing
    {
        public Vector3 center, side, up;
        public float radius, foot, v, wraps, shade;
    }
}
