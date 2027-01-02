using System.Collections.Generic;
using KAVS.World.Trees.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace KAVS.World.Trees.Editor.Tests
{
    public sealed class TreeKitCleanupDependencyTests
    {
        private const string Root = "Assets/__KAVSCleanupDependencyTests";
        private const string GenerationA = Root + "/GenerationA";
        private const string GenerationB = Root + "/GenerationB";

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(Root);
            AssetDatabase.CreateFolder("Assets", "__KAVSCleanupDependencyTests");
            AssetDatabase.CreateFolder(Root, "GenerationA");
            AssetDatabase.CreateFolder(Root, "GenerationB");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Root);
            AssetDatabase.Refresh();
        }

        [Test]
        public void OtherCandidateGenerationProtectsReferencedAsset()
        {
            string meshPath = GenerationA + "/SharedMesh.asset";
            string prefabPath = GenerationB + "/Consumer.prefab";
            Mesh mesh = CreateMesh(meshPath);
            CreatePrefabUsingMesh(prefabPath, mesh);
            AssetDatabase.SaveAssets();

            var candidates = new Dictionary<string, List<string>>
            {
                { GenerationA, new List<string> { meshPath } },
                { GenerationB, new List<string> { prefabPath } }
            };

            HashSet<string> referenced =
                TreeKitBuilder.FindReferencedCandidatePaths(candidates, new List<string>());

            CollectionAssert.Contains(referenced, meshPath);
            CollectionAssert.DoesNotContain(referenced, prefabPath);
        }

        [Test]
        public void ReferencesInsideSameGenerationDoNotProtectGeneration()
        {
            string meshPath = GenerationA + "/SharedMesh.asset";
            string prefabPath = GenerationA + "/InternalConsumer.prefab";
            Mesh mesh = CreateMesh(meshPath);
            CreatePrefabUsingMesh(prefabPath, mesh);
            AssetDatabase.SaveAssets();

            var candidates = new Dictionary<string, List<string>>
            {
                { GenerationA, new List<string> { meshPath, prefabPath } }
            };

            HashSet<string> referenced =
                TreeKitBuilder.FindReferencedCandidatePaths(candidates, new List<string>());

            CollectionAssert.IsEmpty(referenced);
        }

        private static Mesh CreateMesh(string path)
        {
            var mesh = new Mesh { name = "CleanupDependencyTestMesh" };
            mesh.vertices = new[]
            {
                Vector3.zero,
                Vector3.right,
                Vector3.forward
            };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void CreatePrefabUsingMesh(string path, Mesh mesh)
        {
            var consumer = new GameObject("CleanupDependencyTestConsumer");
            consumer.AddComponent<MeshFilter>().sharedMesh = mesh;
            consumer.AddComponent<MeshRenderer>();
            PrefabUtility.SaveAsPrefabAsset(consumer, path);
            Object.DestroyImmediate(consumer);
        }
    }
}
