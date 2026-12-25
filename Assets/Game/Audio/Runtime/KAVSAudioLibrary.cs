using System;
using UnityEngine;
using UnityEngine.Audio;

namespace KAVS.Audio
{
    /// <summary>
    /// Surface values deliberately match TerrainColor's five runtime TerrainLayer indices.
    /// SOIL (layer 1) uses the Mud recordings until the game needs a separate dry-soil set.
    /// </summary>
    public enum KAVSAudioSurface
    {
        Grass = 0,
        Mud = 1,
        Rock = 2,
        Sand = 3,
        Snow = 4
    }

    public enum KAVSAudioAction
    {
        Walk,
        Run,
        Jump,
        Landing
    }

    [Serializable]
    public sealed class KAVSSurfaceAudioClips
    {
        public AudioClip[] walk = Array.Empty<AudioClip>();
        public AudioClip[] run = Array.Empty<AudioClip>();
        public AudioClip[] jump = Array.Empty<AudioClip>();
        public AudioClip[] landing = Array.Empty<AudioClip>();

        public AudioClip[] Get(KAVSAudioAction action)
        {
            switch (action)
            {
                case KAVSAudioAction.Walk: return walk;
                case KAVSAudioAction.Run: return run;
                case KAVSAudioAction.Jump: return jump;
                case KAVSAudioAction.Landing: return landing;
                default: return Array.Empty<AudioClip>();
            }
        }
    }

    [CreateAssetMenu(fileName = "KAVSAudioLibrary", menuName = "KAVS/Audio/Audio Library")]
    public sealed class KAVSAudioLibrary : ScriptableObject
    {
        [Header("Mixer routing")]
        public AudioMixerGroup sfxGroup;

        [Header("Terrain surfaces")]
        public KAVSSurfaceAudioClips grass = new KAVSSurfaceAudioClips();
        public KAVSSurfaceAudioClips mud = new KAVSSurfaceAudioClips();
        public KAVSSurfaceAudioClips rock = new KAVSSurfaceAudioClips();
        public KAVSSurfaceAudioClips sand = new KAVSSurfaceAudioClips();
        public KAVSSurfaceAudioClips snow = new KAVSSurfaceAudioClips();

        [Header("Water")]
        public AudioClip[] waterWalk = Array.Empty<AudioClip>();
        public AudioClip[] waterRun = Array.Empty<AudioClip>();
        public AudioClip[] waterWading = Array.Empty<AudioClip>();
        public AudioClip[] waterSplashSmall = Array.Empty<AudioClip>();
        public AudioClip[] waterSplashBig = Array.Empty<AudioClip>();

        public AudioClip[] GetGroundClips(KAVSAudioSurface surface, KAVSAudioAction action)
        {
            KAVSSurfaceAudioClips set;
            switch (surface)
            {
                case KAVSAudioSurface.Grass: set = grass; break;
                case KAVSAudioSurface.Mud: set = mud; break;
                case KAVSAudioSurface.Rock: set = rock; break;
                case KAVSAudioSurface.Sand: set = sand; break;
                case KAVSAudioSurface.Snow: set = snow; break;
                default: set = grass; break;
            }

            AudioClip[] clips = set != null ? set.Get(action) : null;
            if (clips != null && clips.Length > 0)
                return clips;

            // Snow recordings are intentionally deferred. Keep footsteps audible by using Rock temporarily.
            if (surface == KAVSAudioSurface.Snow)
                return GetGroundClips(KAVSAudioSurface.Rock, action);

            return Array.Empty<AudioClip>();
        }
    }
}
