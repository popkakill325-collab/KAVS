using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KAVS.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace KAVS.Audio.EditorTools
{
    /// <summary>
    /// Builds the runtime clip library from the existing folder layout and creates the basic mixer buses.
    /// This is an explicit editor action; it does not run on every project import.
    /// </summary>
    public static class KAVSAudioLibraryBuilder
    {
        const string AudioRoot = "Assets/Game/Audio";
        const string MixerPath = AudioRoot + "/KAVS_AudioMixer.mixer";
        const string ResourcesFolder = AudioRoot + "/Resources";
        const string LibraryPath = ResourcesFolder + "/KAVSAudioLibrary.asset";

        [MenuItem("KAVS/Audio/Rebuild Runtime Audio")]
        public static void RebuildRuntimeAudio()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
                AssetDatabase.CreateFolder(AudioRoot, "Resources");

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            AudioMixerGroup sfxGroup = EnsureMixerGroups(mixer);

            KAVSAudioLibrary library = AssetDatabase.LoadAssetAtPath<KAVSAudioLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<KAVSAudioLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.sfxGroup = sfxGroup;
            library.grass = BuildSurface("Grass");
            library.mud = BuildSurface("Mud");
            library.rock = BuildSurface("Rock");
            library.sand = BuildSurface("Sand");
            library.snow = BuildSurface("Snow");

            library.waterWalk = LoadClips(AudioRoot + "/Player/Footsteps/Water/Walk");
            library.waterRun = LoadClips(AudioRoot + "/Player/Footsteps/Water/Run");
            library.waterWading = LoadClips(AudioRoot + "/Player/Footsteps/Water/Wading");
            library.waterSplashSmall = LoadClips(AudioRoot + "/Player/Footsteps/Water/Splash/Small");
            library.waterSplashBig = LoadClips(AudioRoot + "/Player/Footsteps/Water/Splash/Big");

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int total = Count(library.grass) + Count(library.mud) + Count(library.rock) +
                        Count(library.sand) + Count(library.snow) +
                        library.waterWalk.Length + library.waterRun.Length + library.waterWading.Length +
                        library.waterSplashSmall.Length + library.waterSplashBig.Length;

            Debug.Log(
                $"[KAVS Audio] Built runtime library: {total} clips. " +
                $"Grass {Count(library.grass)}, Mud/SOIL {Count(library.mud)}, Rock {Count(library.rock)}, " +
                $"Sand {Count(library.sand)}, Snow {Count(library.snow)}, Water " +
                $"{library.waterWalk.Length + library.waterRun.Length + library.waterWading.Length + library.waterSplashSmall.Length + library.waterSplashBig.Length}.",
                library);

            EditorGUIUtility.PingObject(library);
        }

        static KAVSSurfaceAudioClips BuildSurface(string surface)
        {
            string root = AudioRoot + "/Player/Footsteps/" + surface;
            return new KAVSSurfaceAudioClips
            {
                walk = LoadClips(root + "/Walk"),
                run = LoadClips(root + "/Run"),
                jump = LoadClips(root + "/Jump"),
                landing = LoadClips(root + "/Landing")
            };
        }

        static AudioClip[] LoadClips(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                return Array.Empty<AudioClip>();

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
            List<string> paths = new List<string>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!string.IsNullOrEmpty(path) && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    paths.Add(path);
            }

            paths.Sort(StringComparer.Ordinal);
            List<AudioClip> clips = new List<AudioClip>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (clip != null)
                    clips.Add(clip);
                else
                    Debug.LogWarning($"[KAVS Audio] Could not import AudioClip: {paths[i]}");
            }

            return clips.ToArray();
        }

        static int Count(KAVSSurfaceAudioClips clips)
        {
            if (clips == null) return 0;
            return Length(clips.walk) + Length(clips.run) + Length(clips.jump) + Length(clips.landing);
        }

        static int Length(AudioClip[] clips) => clips != null ? clips.Length : 0;

        static AudioMixerGroup EnsureMixerGroups(AudioMixer mixer)
        {
            if (mixer == null)
            {
                Debug.LogWarning($"[KAVS Audio] Mixer asset not found at {MixerPath}. Audio will use the default output.");
                return null;
            }

            try
            {
                Type controllerType = mixer.GetType();
                PropertyInfo masterProperty = controllerType.GetProperty(
                    "masterGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo createGroup = controllerType.GetMethod(
                    "CreateNewGroup", BindingFlags.Instance | BindingFlags.Public, null,
                    new[] { typeof(string), typeof(bool) }, null);
                MethodInfo addChild = controllerType.GetMethod(
                    "AddChildToParent", BindingFlags.Instance | BindingFlags.Public);
                MethodInfo changed = controllerType.GetMethod(
                    "OnSubAssetChanged", BindingFlags.Instance | BindingFlags.Public);

                if (masterProperty == null || createGroup == null || addChild == null || changed == null)
                    throw new MissingMethodException("Unity AudioMixer editor group API was not found.");

                object master = masterProperty.GetValue(mixer);
                string[] groupNames = { "SFX", "Ambience", "Music", "UI" };
                bool modified = false;

                for (int i = 0; i < groupNames.Length; i++)
                {
                    string name = groupNames[i];
                    AudioMixerGroup existing = mixer.FindMatchingGroups("Master/" + name)
                        .FirstOrDefault(group => group != null && group.name == name);
                    if (existing != null)
                        continue;

                    object group = createGroup.Invoke(mixer, new object[] { name, false });
                    addChild.Invoke(mixer, new[] { group, master });
                    EditorUtility.SetDirty((UnityEngine.Object)group);
                    modified = true;
                }

                if (modified)
                {
                    EditorUtility.SetDirty(mixer);
                    changed.Invoke(mixer, null);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.ImportAsset(MixerPath, ImportAssetOptions.ForceUpdate);
                }

                mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
                if (mixer == null)
                    return null;

                AudioMixerGroup[] sfxMatches = mixer.FindMatchingGroups("Master/SFX");
                AudioMixerGroup sfx = sfxMatches.FirstOrDefault(group => group != null && group.name == "SFX");
                if (sfx != null)
                    return sfx;

                AudioMixerGroup[] masterMatches = mixer.FindMatchingGroups("Master");
                return masterMatches.FirstOrDefault(group => group != null && group.name == "Master");
            }
            catch (Exception exception)
            {
                Debug.LogWarning(
                    "[KAVS Audio] Could not create mixer buses through this Unity Editor version. " +
                    "The library will route through Master where possible. " + exception.Message,
                    mixer);

                AudioMixerGroup[] masterMatches = mixer.FindMatchingGroups("Master");
                return masterMatches.FirstOrDefault(group => group != null && group.name == "Master");
            }
        }
    }
}
