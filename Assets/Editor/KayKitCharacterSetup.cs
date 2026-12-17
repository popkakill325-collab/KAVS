using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public sealed class KayKitAnimationManifestFile
{
    public KayKitAnimationManifestSet[] sets;
}

[Serializable]
public sealed class KayKitAnimationManifestSet
{
    public string[] clips;
}

public static class KayKitCharacterSetup
{
    private const string MageModelPath = "Assets/Game/Characters/KayKit/Source/Mage.fbx";
    private const string AnimationManifestPath = "Assets/Game/Characters/KayKit/Animations/Rig_Medium/AnimationManifest.json";
    private const string EquipmentCatalogPath = "Assets/Game/Characters/KayKit/Resources/KayKitEquipmentCatalog.json";
    private const string AnimationFolder = "Assets/Game/Characters/KayKit/Animations/Rig_Medium";
    private const string ControllerPath = "Assets/Game/Characters/KayKit/Controllers/KayKit_Medium.controller";
    private const string MagePrefabPath = "Assets/Game/Characters/KayKit/Prefabs/Mage_Character.prefab";

    [MenuItem("KAVS/Characters/Build and bind KayKit Mage")]
    public static void BuildAndBindMage()
    {
        try
        {
            EnsureFolder("Assets/Game/Characters/KayKit", "Controllers");
            EnsureFolder("Assets/Game/Characters/KayKit", "Prefabs");

            ValidateLfsFile(MageModelPath);
            ConfigureMageAvatar();

            Avatar mageAvatar = LoadHumanAvatar(MageModelPath);
            if (mageAvatar == null)
                throw new InvalidOperationException("Mage.fbx did not produce a valid Humanoid Avatar.");

            string[] animationPaths = Directory.GetFiles(AnimationFolder, "*.fbx", SearchOption.TopDirectoryOnly)
                .Select(p => p.Replace("\\", "/"))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            if (animationPaths.Length != 8)
                throw new InvalidOperationException($"Expected 8 Rig_Medium FBX sets, found {animationPaths.Length}.");

            foreach (string path in animationPaths)
            {
                ValidateLfsFile(path);
                ConfigureAnimationImporter(path, mageAvatar);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            Dictionary<string, AnimationClip> clips = LoadClips(animationPaths);
            ValidateAnimationManifest(clips);
            ValidateEquipmentBindings(clips);

            AnimatorController animatorController = BuildAnimatorController(clips);
            GameObject magePrefab = BuildMagePrefab(mageAvatar, animatorController);
            BindMageToCurrentPlayer(magePrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"KAVS KayKit setup complete: Mage prefab, Humanoid Avatar, {clips.Count} clips and item animation lookup are ready.");
            EditorUtility.DisplayDialog(
                "KayKit Mage setup complete",
                $"Imported and configured {clips.Count} Rig_Medium clips. Mage is bound to the current Player object. No equipment was attached.",
                "OK");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("KayKit setup stopped", exception.Message, "OK");
        }
    }

    private static void ConfigureMageAvatar()
    {
        ModelImporter importer = AssetImporter.GetAtPath(MageModelPath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException($"No ModelImporter found for {MageModelPath}.");

        if (importer.animationType != ModelImporterAnimationType.Human ||
            importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
            !importer.importAnimation)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.SaveAndReimport();
        }
    }

    private static Avatar LoadHumanAvatar(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Avatar>()
            .FirstOrDefault(avatar => avatar != null && avatar.isValid && avatar.isHuman);
    }

    private static void ConfigureAnimationImporter(string path, Avatar avatar)
    {
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) throw new InvalidOperationException($"No ModelImporter found for {path}.");

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        importer.sourceAvatar = avatar;
        importer.importAnimation = true;

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            for (int i = 0; i < clips.Length; i++)
                clips[i].loopTime = ShouldLoop(clips[i].name);
            importer.clipAnimations = clips;
        }

        importer.SaveAndReimport();
    }

    private static bool ShouldLoop(string clipName)
    {
        return clipName == "Idle_A" ||
               clipName == "Idle_B" ||
               clipName == "Jump_Idle" ||
               clipName == "Melee_2H_Idle" ||
               clipName == "Melee_Unarmed_Idle" ||
               clipName == "Melee_Blocking" ||
               clipName == "Ranged_Bow_Aiming_Idle" ||
               clipName == "Ranged_Bow_Idle" ||
               clipName == "Ranged_1H_Aiming" ||
               clipName == "Ranged_2H_Aiming" ||
               clipName == "Ranged_1H_Shooting" ||
               clipName == "Ranged_2H_Shooting" ||
               clipName == "Crawling" ||
               clipName == "Crouching" ||
               clipName == "Sneaking" ||
               clipName == "Fishing_Idle" ||
               clipName == "Running_A" ||
               clipName == "Running_B" ||
               clipName == "Running_HoldingBow" ||
               clipName == "Running_HoldingRifle" ||
               clipName.StartsWith("Walking_", StringComparison.Ordinal) ||
               clipName.StartsWith("Running_Strafe_", StringComparison.Ordinal) ||
               clipName.StartsWith("Holding_", StringComparison.Ordinal) ||
               clipName.StartsWith("Work_", StringComparison.Ordinal) ||
               clipName.StartsWith("Working_", StringComparison.Ordinal) ||
               clipName == "Skeletons_Idle";
    }

    private static void ValidateAnimationManifest(Dictionary<string, AnimationClip> clips)
    {
        TextAsset manifestAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(AnimationManifestPath);
        if (manifestAsset == null)
            throw new InvalidOperationException($"Missing animation manifest: {AnimationManifestPath}");

        KayKitAnimationManifestFile manifest =
            JsonUtility.FromJson<KayKitAnimationManifestFile>(manifestAsset.text);
        if (manifest == null || manifest.sets == null || manifest.sets.Length != 8)
            throw new InvalidOperationException("The Rig_Medium animation manifest is invalid or incomplete.");

        string[] required = manifest.sets
            .Where(set => set != null && set.clips != null)
            .SelectMany(set => set.clips)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string[] missing = required
            .Where(name => !clips.ContainsKey(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (missing.Length > 0)
            throw new InvalidOperationException(
                "Unity did not import these expected Rig_Medium animation clips:\n" +
                string.Join(", ", missing));
    }

    private static void ValidateEquipmentBindings(Dictionary<string, AnimationClip> clips)
    {
        TextAsset catalogAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(EquipmentCatalogPath);
        if (catalogAsset == null)
            throw new InvalidOperationException($"Missing equipment catalog: {EquipmentCatalogPath}");

        KayKitEquipmentCatalogFile catalog =
            JsonUtility.FromJson<KayKitEquipmentCatalogFile>(catalogAsset.text);
        if (catalog == null || catalog.items == null || catalog.items.Length != 26)
            throw new InvalidOperationException("The KayKit equipment catalog must contain exactly 26 selected game item IDs.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (KayKitEquipmentItem item in catalog.items)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.id) || !ids.Add(item.id))
                throw new InvalidOperationException("The equipment catalog contains a missing or duplicate item ID.");

            string[][] bindings =
            {
                item.attack, item.block, item.aim, item.draw, item.reload,
                item.fire, item.use, item.throwActions, item.toolAction
            };

            foreach (string[] group in bindings)
            {
                if (group == null) continue;
                foreach (string clipName in group)
                {
                    if (!clips.ContainsKey(clipName))
                        throw new InvalidOperationException(
                            $"Item {item.id} references an animation that Unity did not import: {clipName}");
                }
            }
        }
    }

    private static Dictionary<string, AnimationClip> LoadClips(IEnumerable<string> paths)
    {
        var result = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            foreach (AnimationClip clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
            {
                if (clip == null || string.IsNullOrWhiteSpace(clip.name)) continue;
                if (!result.ContainsKey(clip.name)) result.Add(clip.name, clip);
            }
        }
        return result;
    }

    private static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("MotionSpeed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Jump", AnimatorControllerParameterType.Bool);
        controller.AddParameter("FreeFall", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Crouch", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimationClip idle = RequireClip(clips, "Idle_A");
        AnimationClip walk = RequireClip(clips, "Walking_A");
        AnimationClip run = RequireClip(clips, "Running_A");

        var blendTree = new BlendTree
        {
            name = "KayKit Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Speed",
            useAutomaticThresholds = false
        };
        blendTree.AddChild(idle, 0f);
        blendTree.AddChild(walk, 1.5f);
        blendTree.AddChild(run, 4f);
        AssetDatabase.AddObjectToAsset(blendTree, controller);

        AnimatorState locomotion = machine.AddState("Locomotion", new Vector3(250, 40, 0));
        locomotion.motion = blendTree;
        machine.defaultState = locomotion;

        AnimatorState crouchIdle = AddState(machine, "Crouch_Idle", RequireClip(clips, "Crouching"), new Vector3(520, 200, 0));
        AnimatorState crouchMove = AddState(machine, "Crouch_Move", RequireClip(clips, "Sneaking"), new Vector3(520, 310, 0));
        AddConditionalTransition(
            locomotion, crouchIdle,
            (AnimatorConditionMode.If, "Crouch", 0f),
            (AnimatorConditionMode.Less, "Speed", 0.1f));
        AddConditionalTransition(
            locomotion, crouchMove,
            (AnimatorConditionMode.If, "Crouch", 0f),
            (AnimatorConditionMode.Greater, "Speed", 0.1f));
        AddConditionalTransition(
            crouchIdle, crouchMove,
            (AnimatorConditionMode.If, "Crouch", 0f),
            (AnimatorConditionMode.Greater, "Speed", 0.1f));
        AddConditionalTransition(
            crouchMove, crouchIdle,
            (AnimatorConditionMode.If, "Crouch", 0f),
            (AnimatorConditionMode.Less, "Speed", 0.1f));
        AddConditionalTransition(crouchIdle, locomotion, (AnimatorConditionMode.IfNot, "Crouch", 0f));
        AddConditionalTransition(crouchMove, locomotion, (AnimatorConditionMode.IfNot, "Crouch", 0f));

        AnimatorState jumpStart = AddState(machine, "Jump_Start", RequireClip(clips, "Jump_Start"), new Vector3(250, 180, 0));
        AnimatorState inAir = AddState(machine, "In_Air", RequireClip(clips, "Jump_Idle"), new Vector3(520, 180, 0));
        AnimatorState land = AddState(machine, "Jump_Land", RequireClip(clips, "Jump_Land"), new Vector3(790, 180, 0));
        AddConditionalTransition(locomotion, jumpStart, (AnimatorConditionMode.If, "Jump", 0f));
        AddConditionalTransition(locomotion, inAir, (AnimatorConditionMode.If, "FreeFall", 0f));
        AnimatorStateTransition jumpToAir = jumpStart.AddTransition(inAir);
        SetExitTransition(jumpToAir, 0.9f);
        AddConditionalTransition(inAir, land, (AnimatorConditionMode.If, "Grounded", 0f));
        AnimatorStateTransition landToMove = land.AddTransition(locomotion);
        SetExitTransition(landToMove, 0.9f);

        var reserved = new HashSet<string>(StringComparer.Ordinal)
        {
            "T-Pose", "Idle_A", "Walking_A", "Running_A", "Crouching", "Sneaking",
            "Jump_Start", "Jump_Idle", "Jump_Land"
        };

        int index = 0;
        foreach (KeyValuePair<string, AnimationClip> pair in clips.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            string clipName = pair.Key;
            if (reserved.Contains(clipName) ||
                clipName.StartsWith("Skeletons_", StringComparison.Ordinal) ||
                clipName.StartsWith("EXPERIMENTAL_", StringComparison.Ordinal))
                continue;

            AnimatorState actionState = AddState(
                machine,
                "Action_" + clipName,
                pair.Value,
                new Vector3(250 + (index % 5) * 220, 420 + (index / 5) * 70, 0));
            AnimatorStateTransition returnToLocomotion = actionState.AddTransition(locomotion);
            SetExitTransition(returnToLocomotion, 0.95f);
            index++;
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimationClip RequireClip(Dictionary<string, AnimationClip> clips, string name)
    {
        if (clips.TryGetValue(name, out AnimationClip clip)) return clip;
        throw new InvalidOperationException($"Required animation clip is missing: {name}");
    }

    private static AnimatorState AddState(AnimatorStateMachine machine, string name, Motion motion, Vector3 position)
    {
        AnimatorState state = machine.AddState(name, position);
        state.motion = motion;
        return state;
    }

    private static void AddConditionalTransition(
        AnimatorState from,
        AnimatorState to,
        params (AnimatorConditionMode mode, string parameter, float threshold)[] conditions)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = 0.1f;
        foreach (var condition in conditions)
            transition.AddCondition(condition.mode, condition.threshold, condition.parameter);
    }

    private static void SetExitTransition(AnimatorStateTransition transition, float exitTime)
    {
        transition.hasExitTime = true;
        transition.exitTime = exitTime;
        transition.hasFixedDuration = true;
        transition.duration = 0.08f;
        transition.canTransitionToSelf = false;
    }

    private static GameObject BuildMagePrefab(Avatar avatar, AnimatorController controller)
    {
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MageModelPath);
        if (modelAsset == null) throw new InvalidOperationException($"Could not load {MageModelPath}.");

        GameObject instance = PrefabUtility.InstantiatePrefab(modelAsset) as GameObject;
        if (instance == null) instance = UnityEngine.Object.Instantiate(modelAsset);

        instance.name = "Mage_Character";
        Animator animator = instance.GetComponentInChildren<Animator>(true);
        if (animator == null) animator = instance.AddComponent<Animator>();
        animator.avatar = avatar;
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        KayKitAnimationDriver driver = instance.GetComponent<KayKitAnimationDriver>();
        if (driver == null) instance.AddComponent<KayKitAnimationDriver>();

        EnsureFolder("Assets/Game/Characters/KayKit", "Prefabs");
        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, MagePrefabPath);
        UnityEngine.Object.DestroyImmediate(instance);
        if (savedPrefab == null) throw new InvalidOperationException("Unity failed to save Mage_Character.prefab.");
        return savedPrefab;
    }

    private static void BindMageToCurrentPlayer(GameObject magePrefab)
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null)
        {
            Debug.LogWarning("No active GameObject tagged Player was found. Mage prefab and Animator Controller were created, but the scene binding was skipped.");
            return;
        }

        StarterAssets.ThirdPersonController movement = player.GetComponent<StarterAssets.ThirdPersonController>();
        Transform cameraTarget = movement != null && movement.CinemachineCameraTarget != null
            ? movement.CinemachineCameraTarget.transform
            : null;

        if (cameraTarget != null && cameraTarget.IsChildOf(player.transform))
            cameraTarget.SetParent(player.transform, true);

        Transform oldMage = player.transform.Find("KayKit_Mage_Character");
        if (oldMage != null) UnityEngine.Object.DestroyImmediate(oldMage.gameObject);

        Transform oldGeometry = player.transform.Find("Geometry");
        if (oldGeometry != null) oldGeometry.gameObject.SetActive(false);

        Transform oldSkeleton = player.transform.Find("Skeleton");
        if (oldSkeleton != null) oldSkeleton.gameObject.SetActive(false);

        foreach (Animator oldAnimator in player.GetComponents<Animator>())
            UnityEngine.Object.DestroyImmediate(oldAnimator);

        GameObject character = PrefabUtility.InstantiatePrefab(magePrefab, player.scene) as GameObject;
        if (character == null) character = UnityEngine.Object.Instantiate(magePrefab);
        character.name = "KayKit_Mage_Character";
        character.transform.SetParent(player.transform, false);
        character.transform.localPosition = Vector3.zero;
        character.transform.localRotation = Quaternion.identity;
        character.transform.localScale = Vector3.one;
        SetLayerRecursively(character.transform, player.layer);

        Scene activeScene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveOpenScenes();
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        foreach (Transform child in root)
            SetLayerRecursively(child, layer);
    }

    private static void ValidateLfsFile(string assetPath)
    {
        string fullPath = Path.GetFullPath(assetPath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Required asset is missing: {assetPath}. Sync the latest main branch.");
        long size = new FileInfo(fullPath).Length;
        if (size < 1024)
            throw new InvalidOperationException($"{assetPath} is only {size} bytes. Git LFS did not download the actual FBX. Install/enable Git LFS and sync again.");
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (AssetDatabase.IsValidFolder(path)) return;
        if (!AssetDatabase.IsValidFolder(parent))
            throw new DirectoryNotFoundException($"Unity asset folder does not exist: {parent}");
        AssetDatabase.CreateFolder(parent, child);
    }
}
