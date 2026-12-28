using KAVS.World.Trees.Chopping;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace KAVS.World.Trees.Chopping.Editor
{
    internal static class ChopSetupMenu
    {
        private const string Root = "Tools/KAVS/Trees/Chopping/";
        private const string ResourcesFolder = "Assets/Game/World/Trees/Chopping/Resources";
        private const string Folder = ResourcesFolder + "/KAVSTreeProfiles";

        [MenuItem(Root + "1. Create Profile Assets")]
        private static void CreateProfiles()
        {
            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
                AssetDatabase.CreateFolder("Assets/Game/World/Trees/Chopping", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(ResourcesFolder, "KAVSTreeProfiles");
            foreach (var species in TreeProfile.BuiltInNames)
            {
                string path = Folder + "/" + species + ".asset";
                if (AssetDatabase.LoadAssetAtPath<TreeProfile>(path) != null) continue;   // keeps your edits
                AssetDatabase.CreateAsset(TreeProfile.CreateDefault(species), path);
            }
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<TreeProfile>(Folder + "/Oak.asset");
        }

        [MenuItem(Root + "2. Make Selection Choppable")]
        private static void MakeChoppable()
        {
            AddTags();
            foreach (var go in Selection.gameObjects)
            {
                if (ChopProfiles.Recognises(go)) Add(go);
                else
                {
                    // a forest root: children are handled when the scene starts
                    if (go.GetComponent<TreeChopAutoSetup>() == null)
                        Fill(Undo.AddComponent<TreeChopAutoSetup>(go));
                    foreach (Transform child in go.transform) ClearStatic(child.gameObject);
                }
            }
        }

        [MenuItem(Root + "3. Add Chop Tool To Main Camera")]
        private static void AddTool()
        {
            var cam = Camera.main;
            if (cam == null) { Debug.LogWarning("No camera tagged MainCamera in the scene."); return; }
            if (cam.GetComponent<ChopTool>() == null) Undo.AddComponent<ChopTool>(cam.gameObject);
            Selection.activeGameObject = cam.gameObject;
        }

        [MenuItem(Root + "Add Ground Under Forest")]
        private static void AddGround()
        {
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "ChopGround";
            plane.transform.localScale = new Vector3(20f, 1f, 20f);
            Undo.RegisterCreatedObjectUndo(plane, "Add ground");
        }

        private static void Add(GameObject go)
        {
            ClearStatic(go);
            if (go.GetComponent<ChoppableTree>() != null) return;
            var tree = Undo.AddComponent<ChoppableTree>(go);
            tree.profile = AssetDatabase.LoadAssetAtPath<TreeProfile>(Folder + "/" + ChopProfiles.ForTree(go).matchName + ".asset");
        }

        private static void Fill(TreeChopAutoSetup setup)
        {
            foreach (var species in TreeProfile.BuiltInNames)
            {
                var p = AssetDatabase.LoadAssetAtPath<TreeProfile>(Folder + "/" + species + ".asset");
                if (p != null) setup.profiles.Add(p);
            }
            EditorUtility.SetDirty(setup);
        }

        /// <summary>Static batched trees cannot move, so they cannot shake or fall.</summary>
        private static void ClearStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        private static void AddTags()
        {
            foreach (var tag in new[] { "ChopTree", "ChopLog", "ChopStump" })
                if (System.Array.IndexOf(InternalEditorUtility.tags, tag) < 0) InternalEditorUtility.AddTag(tag);
        }
    }
}
