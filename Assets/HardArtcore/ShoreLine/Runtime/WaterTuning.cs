using System;
using UnityEngine;

namespace HardArtcore.ShoreLine
{
    /// <summary>
    /// Changes a water material's waves and scroll speeds while the game runs, with no visible jump. Waves, normals, foam,
    /// shore bands and caustics all move by "speed x time", so setting a new speed directly would leap every one of them to
    /// where the new speed would have put it by now. These calls also re-base the material's hidden _WavePhase and
    /// _ScrollPhase so each value carries on from exactly where it is. Call them every frame to blend smoothly (weather,
    /// a storm rolling in), then every <see cref="WaterSurface"/> drawing with the material re-reads its waves, so
    /// <see cref="WaterSurface.SampleHeight(Vector3)"/> and buoyancy follow at once.
    /// <para>In play mode in the Editor, changes to a material asset are kept after play stops. Pass an instance
    /// (<c>renderer.material</c>) unless you mean to change the asset.</para>
    /// </summary>
    public static class WaterTuning
    {
        static readonly int[] WaveIds =
            { Shader.PropertyToID("_WaveA"), Shader.PropertyToID("_WaveB"), Shader.PropertyToID("_WaveC"), Shader.PropertyToID("_WaveD") };
        static readonly int WaveSpeedId = Shader.PropertyToID("_WaveSpeed");
        static readonly int WavePhaseId = Shader.PropertyToID("_WavePhase");
        static readonly int ScrollPhaseId = Shader.PropertyToID("_ScrollPhase");
        static readonly int[] ScrollSpeedIds =
        {
            Shader.PropertyToID("_NormalSpeed"), Shader.PropertyToID("_FoamSpeed"),
            Shader.PropertyToID("_ShoreWaveSpeed"), Shader.PropertyToID("_CausticsSpeed"),
        };

        /// <summary>
        /// Sets the first <c>waves.Length</c> (1 to 4) waves, packed like _WaveA.._WaveD (dirX, dirZ, steepness, wavelength),
        /// and the wave speed. Waves past <c>waves.Length</c> and _WaveCount are left as they are; fade a wave in or out
        /// with its steepness. The surface stays continuous at <paramref name="anchorWS"/> (XZ used): changing a wave's
        /// direction or wavelength changes the whole wave train, and the farther a point is from the anchor, the more it
        /// slides. Use a point near where the player looks, such as the camera, and change things gradually.
        /// </summary>
        public static void SetWaves(Material water, ReadOnlySpan<Vector4> waves, float waveSpeed, Vector3 anchorWS)
        {
            if (water == null) throw new ArgumentNullException(nameof(water));
            if (waves.Length < 1 || waves.Length > 4) throw new ArgumentOutOfRangeException(nameof(waves), "1 to 4 waves");

            double time = WaterSurface.ShaderTime;
            var anchor = new Vector2(anchorWS.x, anchorWS.z);
            float oldSpeed = water.GetFloat(WaveSpeedId);
            var phase = water.GetVector(WavePhaseId);
            for (int i = 0; i < waves.Length; i++)
            {
                double before = GerstnerWaves.RawPhase(water.GetVector(WaveIds[i]), oldSpeed, time, anchor);
                double after = GerstnerWaves.RawPhase(waves[i], waveSpeed, time, anchor);
                phase[i] = Wrap(phase[i] + before - after);
                water.SetVector(WaveIds[i], waves[i]);
            }
            for (int i = waves.Length; i < 4; i++) // the other waves keep their shape, only the speed changes
            {
                var w = water.GetVector(WaveIds[i]);
                phase[i] = Wrap(phase[i] + GerstnerWaves.RawPhase(w, oldSpeed, time, anchor) - GerstnerWaves.RawPhase(w, waveSpeed, time, anchor));
            }
            water.SetFloat(WaveSpeedId, waveSpeed);
            water.SetVector(WavePhaseId, phase);
            RefreshSurfaces(water);
        }

        /// <summary>Sets Normal Speed, Foam Speed, the shore Band Speed and Caustics Speed, each carrying on from where it is.</summary>
        public static void SetScrollSpeeds(Material water, float normalSpeed, float foamSpeed, float shoreBandSpeed, float causticsSpeed)
        {
            if (water == null) throw new ArgumentNullException(nameof(water));
            double time = WaterSurface.ShaderTime;
            var phase = water.GetVector(ScrollPhaseId);
            var speeds = new Vector4(normalSpeed, foamSpeed, shoreBandSpeed, causticsSpeed);
            for (int i = 0; i < 4; i++)
            {
                // Each scroll is speed * time + phase: keep it the same at this moment.
                phase[i] = (float)(phase[i] + (water.GetFloat(ScrollSpeedIds[i]) - (double)speeds[i]) * time);
                water.SetFloat(ScrollSpeedIds[i], speeds[i]);
            }
            water.SetVector(ScrollPhaseId, phase);
        }

        static float Wrap(double radians) => (float)(radians - 2.0 * Math.PI * Math.Floor(radians / (2.0 * Math.PI)));

        static void RefreshSurfaces(Material water)
        {
            var surfaces = WaterSurface.Active;
            for (int i = 0; i < surfaces.Count; i++) // not foreach: an interface enumerator allocates every frame
                if (surfaces[i].Material == water)
                    surfaces[i].RefreshWaveCache();
        }
    }
}
