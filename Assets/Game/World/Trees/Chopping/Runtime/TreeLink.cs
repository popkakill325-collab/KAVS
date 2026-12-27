using System;
using System.Reflection;
using UnityEngine;

namespace SolarpunkChopping
{
    /// <summary>One ring of the standing trunk (tree local space), see SolarpunkTrees.SpineRing.</summary>
    public struct TrunkRing
    {
        public Vector3 center, side, up;
        public float radius, foot, v, wraps, shade;
    }

    /// <summary>
    /// Reads what the tree generator says about a tree (SolarpunkTreeInfo and its data asset). Everything is
    /// found and read by name, so this module compiles and works without the generator.
    /// </summary>
    public sealed class TreeLink
    {
        private const string Component = "SolarpunkTreeInfo";
        private const int Contract = 2;

        public string species;
        public float height, trunkRadius, crownRadius;
        public Vector3 crownCenter;
        public TrunkRing[] spine;
        public Color bark, foliageA, foliageB;

        /// <summary>Null when the object carries no (or an unknown) tree description.</summary>
        public static TreeLink Read(GameObject tree)
        {
            var source = tree.GetComponent(Component);
            if (source == null) return null;
            try
            {
                if ((int)Value(source, "contract") != Contract)
                {
                    Debug.LogWarning("SolarpunkChopping: update SolarpunkTrees and rebuild the kit; using profile values.", tree);
                    return null;
                }
                object data = Value(source, "data");
                if (data == null || data.Equals(null)) return null;
                var link = new TreeLink();
                foreach (var field in typeof(TreeLink).GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (field.Name != nameof(spine)) field.SetValue(link, Value(data, field.Name));

                var rings = (Array)Value(data, nameof(spine));
                link.spine = new TrunkRing[rings.Length];
                var ringFields = typeof(TrunkRing).GetFields();
                for (int i = 0; i < rings.Length; i++)
                {
                    object from = rings.GetValue(i), to = new TrunkRing();
                    foreach (var field in ringFields) field.SetValue(to, Value(from, field.Name));
                    link.spine[i] = (TrunkRing)to;
                }
                return link;
            }
            catch (Exception e) when (e is NullReferenceException || e is ArgumentException || e is InvalidCastException)
            {
                Debug.LogWarning("SolarpunkChopping: " + Component + " does not match, using the profile values.", tree);
                return null;
            }
        }

        private static object Value(object source, string name) => source.GetType().GetField(name).GetValue(source);

        /// <summary>Distance along the trunk at which it first reaches the given height.</summary>
        public float DistanceAtHeight(float y)
        {
            float run = 0f;
            for (int i = 1; i < spine.Length; i++)
            {
                Vector3 a = spine[i - 1].center, b = spine[i].center;
                float step = Vector3.Distance(a, b);
                if (b.y >= y && b.y > a.y) return run + step * Mathf.Clamp01((y - a.y) / (b.y - a.y));
                run += step;
            }
            return run;
        }

        /// <summary>Distance along the trunk up to which the wood is thick enough for a log.</summary>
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

        /// <summary>The rings between two distances, with exact rings at both ends.</summary>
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

        private static TrunkRing Lerp(TrunkRing a, TrunkRing b, float t) => new TrunkRing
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
