using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Vefects
{
    /// <summary>Demo only: the air of the hall follows the water. Sun, warm mist, cold and almost dark.</summary>
    [ExecuteAlways]
    public class Demo_Water_Lighting : MonoBehaviour
    {
        [Tooltip("The water to follow. Empty = the one in the scene")]
        public Vefects_Water Water;
        [Tooltip("Off = always the mood of calm water. For rooms with many waters")]
        public bool Follow = true;
        [Tooltip("Goes out as the water gets rough")]
        public Light Sun;
        public float Sun_Intensity = 1;
        [Tooltip("One volume per mood: sun, mist, cold and dark")]
        public Volume[] Moods;
        [Tooltip("The film look of each mood. While playing they melt into each other")]
        public Texture2D[] Film;
        [Tooltip("Light that enters the water. It does not change with the mood")]
        public Color Ambient = new Color(1.31f, 1.31f, 1.17f);
        [Tooltip("Multiplies the fog of every mood")]
        public float Fog_Amount = 1;
        [Tooltip("Tints the fog of every mood. Black = the distance only gets darker")]
        public Color Fog_Tint = Color.white;

        [Range(0, 1), Tooltip("How much of the hall is seen in the water. Every mood dims it too")]
        public float Reflections = 0.65f;

        // Linear colours, the same as in Unreal
        static readonly Vector4[] Fog = { new Vector4(0.838f, 1.102f, 1.317f, 0.00125f), new Vector4(0.790f, 0.743f, 0.647f, 0.00305f), new Vector4(0.183f, 0.270f, 0.266f, 0.00256f), new Vector4(0.060f, 0.100f, 0.108f, 0.00291f) };
        static readonly Vector4[] Tone = { new Vector4(1, 1, 1, 1), new Vector4(0.889f, 0.889f, 0.889f, 0.889f), new Vector4(0.504f, 0.663f, 0.687f, 0.63f), new Vector4(0.23f, 0.343f, 0.4f, 0.37f) };
        static readonly Vector4[] Sky = { new Vector4(1, 0.95f, 0.88f, 1), new Vector4(1, 0.95f, 0.88f, 0.7f), new Vector4(0.8f, 1, 0.96f, 0), new Vector4(0.62f, 0.88f, 0.95f, 0) };
        static readonly float[] Sun_Levels = { 1, 0.42f, 0, 0 };
        static readonly int Demo_Light = Shader.PropertyToID("_VW_Demo_Light"), Demo_Sky = Shader.PropertyToID("_VW_Demo_Sky");
        float shown = -1; Texture2D blend; Color32[][] looks; Color32[] mix; VolumeProfile profile; GameObject film;

        void OnEnable() => shown = -1;
        void OnValidate() => shown = -1;
        void OnDisable() { Shader.SetGlobalVector(Demo_Light, Vector4.zero); Shader.SetGlobalVector(Demo_Sky, Vector4.zero); if (film) { Destroy(film); Destroy(profile); Destroy(blend); } }

        void LateUpdate()
        {
            var water = Water ? Water : Vefects_Water.Instance; float level = water && Follow ? Application.isPlaying ? water.Current_Intensity : water.Intensity : 1;
            if (Mathf.Abs(level - shown) > 0.0005f) Apply(level);
        }

        /// <summary>Still and Calm have sun, Hazy is mist, Rough is cold, Dark and Storm are almost dark.</summary>
        public void Apply(float level)
        {
            shown = level; float mood = Mathf.Clamp(level - 1, 0, 2.999f); int i = (int)mood; float t = mood - i;
            Vector4 fog = Vector4.Lerp(Fog[i], Fog[i + 1], t), tone = Vector4.Lerp(Tone[i], Tone[i + 1], t);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = fog.w * Fog_Amount; RenderSettings.fogColor = new Color(fog.x * Fog_Tint.r, fog.y * Fog_Tint.g, fog.z * Fog_Tint.b, 1).gamma; if (Sun) Sun.intensity = Sun_Intensity * Mathf.Lerp(Sun_Levels[i], Sun_Levels[i + 1], t);
            // The light is baked: the materials of the demo dim it
            Shader.SetGlobalVector(Demo_Light, tone); Shader.SetGlobalVector(Demo_Sky, Vector4.Lerp(Sky[i], Sky[i + 1], t));
            var water = Water ? Water : Vefects_Water.Instance; if (water && Follow) water.Reflection_Color = new Color(tone.x * Reflections, tone.y * Reflections, tone.z * Reflections).gamma;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Ambient.gamma;
            if (Moods != null) for (int m = 1; m < Moods.Length; m++) if (Moods[m]) Moods[m].weight = Mathf.Clamp01(mood - m + 1);
            if (Application.isPlaying && Film != null && Film.Length == 4) Blend_Film(i, t);
        }

        /// <summary>URP jumps from one lookup texture to the next. This mixes them.</summary>
        void Blend_Film(int i, float t)
        {
            if (!film)
            {
                looks = System.Array.ConvertAll(Film, q => q.GetPixels32()); mix = new Color32[looks[0].Length]; blend = new Texture2D(Film[0].width, Film[0].height, TextureFormat.RGBA32, false, true) { name = "Vefects Water Film", wrapMode = TextureWrapMode.Clamp };
                profile = ScriptableObject.CreateInstance<VolumeProfile>(); var lookup = profile.Add<ColorLookup>(); lookup.texture.Override(blend); lookup.contribution.Override(1);
                film = new GameObject("Vefects Water Film") { hideFlags = HideFlags.HideAndDontSave }; var volume = film.AddComponent<Volume>(); volume.priority = 100; volume.sharedProfile = profile;
            }
            Color32[] a = looks[i], b = looks[Mathf.Min(i + 1, 3)]; for (int k = 0; k < mix.Length; k++) mix[k] = Color32.LerpUnclamped(a[k], b[k], t); blend.SetPixels32(mix); blend.Apply(false);
        }
    }
}
