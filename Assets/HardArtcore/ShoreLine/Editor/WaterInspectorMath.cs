using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace HardArtcore.ShoreLine.Editor
{
    /// <summary>The water inspector's logic that isn't drawing: wave angles, tier hints, the wave-fade fit and
    /// per-material vector writes (so a multi-selection keeps each material's own values).</summary>
    internal static class WaterInspectorMath
    {
        /// <summary>Compass angle of a wave direction on XZ: 0° = +Z, 90° = +X. A zero vector reads as 0°.</summary>
        public static float DirectionToAngle(Vector2 dirXZ)
        {
            if (dirXZ.sqrMagnitude < 1e-12f) return 0f;
            float a = Mathf.Atan2(dirXZ.x, dirXZ.y) * Mathf.Rad2Deg;
            return a < 0f ? a + 360f : a;
        }

        /// <summary>Unit XZ direction for a compass angle (see <see cref="DirectionToAngle"/>).</summary>
        public static Vector2 AngleToDirection(float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r), Mathf.Cos(r));
        }

        /// <summary>The tier to suggest for a switched-off feature, only when it's above the material's tier.</summary>
        public static QualityTier? TierHint(string keyword, QualityTier current)
        {
            var min = WaterQuality.MinimumTier(keyword);
            return min.HasValue && min.Value > current ? min : null;
        }

        /// <summary>
        /// Smallest wave-fade limit among Ocean Mode surfaces with an ocean-layout mesh that draw one of
        /// <paramref name="targets"/> and fade past their fine grid; null when none does.
        /// </summary>
        public static float? FadeLimit(IReadOnlyList<Material> targets, IEnumerable<WaterSurface> surfaces)
        {
            float? limit = null;
            foreach (var ws in surfaces)
            {
                // No ocean layout, or a grid too small to hold any wave: the Water Surface inspector covers those.
                if (ws == null || !ws.OceanMode || ws.GridStep <= 0f || ws.WaveFadeLimit <= 0f || ws.WaveFadeFitsGrid) continue;
                var m = ws.Material;
                bool used = false;
                for (int i = 0; i < targets.Count && !used; i++) used = targets[i] == m;
                if (used && (!limit.HasValue || ws.WaveFadeLimit < limit.Value)) limit = ws.WaveFadeLimit;
            }
            return limit;
        }

        /// <summary>
        /// Largest reach (m) among Generated Ocean Mode surfaces that draw one of <paramref name="targets"/> with a Wave Fade
        /// End below that reach, so Visible To hides waves the mesh could show; null when none does.
        /// </summary>
        public static float? ReachBeyondVisibleTo(IReadOnlyList<Material> targets, IEnumerable<WaterSurface> surfaces)
        {
            float? reach = null;
            foreach (var ws in surfaces)
            {
                if (ws == null || !ws.OceanMode || ws.MeshSource != MeshSource.Generated) continue;
                var m = ws.Material;
                bool used = false;
                for (int i = 0; i < targets.Count && !used; i++) used = targets[i] == m;
                if (!used || !m.HasProperty("_WaveFadeEnd")) continue;
                float r = Reach(OceanLevels.Layout(ws.ResolvedWaveDistance), Mathf.Abs(ws.transform.lossyScale.x));
                if (m.GetFloat("_WaveFadeEnd") < r && (!reach.HasValue || r > reach.Value)) reach = r;
            }
            return reach;
        }

        // The Wave Distance reach: how far from the camera a 12 m swell keeps at least half its height (weights fall with distance).
        static float Reach(OceanLayout l, float scale)
        {
            var world = new OceanLayout { FineSpacing = l.FineSpacing * scale, HalfSizes = new float[l.HalfSizes.Length] };
            for (int i = 0; i < l.HalfSizes.Length; i++) world.HalfSizes[i] = l.HalfSizes[i] * scale;
            float near = 0f, far = world.HalfSizes[world.Rings];
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (near + far);
                if (OceanLod.WeightAt(12f, mid, world) >= 0.5f) near = mid; else far = mid;
            }
            return near;
        }

        /// <summary>Moves the fade end to <paramref name="limit"/>, scaling the start to keep the ramp's proportion.</summary>
        public static (float start, float end) FitFade(float start, float end, float limit) =>
            (end > 0f ? start * (limit / end) : 0f, limit);

        /// <summary>Sets Wave Fade Start on each material; its own End moves only where it would fall below the Start.</summary>
        public static void ApplyFadeStart(IReadOnlyList<Material> targets, float start)
        {
            start = Mathf.Max(0f, start);
            Undo.RecordObjects(ToArray(targets), "Change Visible To");
            foreach (var m in targets)
            {
                m.SetFloat("_WaveFadeStart", start);
                if (m.GetFloat("_WaveFadeEnd") < start) m.SetFloat("_WaveFadeEnd", start);
                EditorUtility.SetDirty(m);
            }
        }

        /// <summary>Sets Wave Fade End on each material; its own Start moves only where it would sit past the End.</summary>
        public static void ApplyFadeEnd(IReadOnlyList<Material> targets, float end)
        {
            end = Mathf.Max(0f, end);
            Undo.RecordObjects(ToArray(targets), "Change Visible To");
            foreach (var m in targets)
            {
                m.SetFloat("_WaveFadeEnd", end);
                if (m.GetFloat("_WaveFadeStart") > end) m.SetFloat("_WaveFadeStart", end);
                EditorUtility.SetDirty(m);
            }
        }

        /// <summary>Sets one component of a vector property on each material, keeping its other components.</summary>
        public static void ApplyVectorComponent(IReadOnlyList<Material> targets, string property, int component, float value)
        {
            Undo.RecordObjects(ToArray(targets), "Change " + property);
            foreach (var m in targets)
            {
                var v = m.GetVector(property);
                v[component] = value;
                m.SetVector(property, v);
                EditorUtility.SetDirty(m);
            }
        }

        /// <summary>Sets a wave's direction (components 0 and 1) on each material, keeping steepness and wavelength.</summary>
        public static void ApplyDirection(IReadOnlyList<Material> targets, string property, float degrees)
        {
            var dir = AngleToDirection(degrees);
            Undo.RecordObjects(ToArray(targets), "Change " + property + " Direction");
            foreach (var m in targets)
            {
                var v = m.GetVector(property);
                v.x = dir.x;
                v.y = dir.y;
                m.SetVector(property, v);
                EditorUtility.SetDirty(m);
            }
        }

        static Object[] ToArray(IReadOnlyList<Material> targets)
        {
            var a = new Object[targets.Count];
            for (int i = 0; i < a.Length; i++) a[i] = targets[i];
            return a;
        }
    }
}
