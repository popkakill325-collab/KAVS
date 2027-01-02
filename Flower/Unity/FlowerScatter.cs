using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlowerForge
{
    [System.Serializable]
    public class FlowerKind
    {
        public GameObject model;
        [Min(0)] public float weight = 1;
    }

    // Сеет цветы на коллайдеры и рисует инстансингом, без GameObject на каждый цветок.
    public class FlowerScatter : MonoBehaviour
    {
        public Material baseMaterial; // ассет нужен, чтобы билд не вырезал инстансинг
        public Texture2D atlas;
        public FlowerKind[] kinds;

        [Header("Посев")]
        public Vector2 area = new Vector2(30, 30);
        public int count = 1500;
        public int seed = 7;
        public LayerMask ground = ~0;
        [Range(0, 60)] public float maxSlope = 35;
        public Vector2 scale = new Vector2(0.8f, 1.25f);
        [Min(0.5f)] public float patchSize = 3.5f;
        [Range(0, 0.6f)] public float bareAmount = 0.35f;

        [Header("Дальность")]
        public float lod1Distance = 12;
        public float impostorDistance = 28;
        public float maxDistance = 70;

        [Header("Вид")]
        public Color grassColor = new Color(0.28f, 0.45f, 0.16f);
        public float wind = 0.06f;
        public Transform pusher;
        public float pushRadius = 0.7f;

        const int BatchSize = 500;
        const float CellSize = 6f;

        class Model
        {
            public readonly Mesh[] mesh = new Mesh[3];
            public readonly Matrix4x4[] local = new Matrix4x4[3];
            public float weight;
        }

        class Batch
        {
            public Model model;
            public Matrix4x4[][] matrices;
            public Bounds bounds;
        }

        readonly List<Batch> batches = new List<Batch>();
        Material meshMaterial, cardMaterial;
        static readonly int PusherId = Shader.PropertyToID("_FlowerPusher");

        IEnumerator Start()
        {
            // даём процедурной земле создать коллайдеры
            yield return null;
            yield return new WaitForFixedUpdate();
            Rebuild();
        }

        [ContextMenu("Пересеять")]
        public void Rebuild()
        {
            Clear();
            if (!baseMaterial || !atlas || kinds == null || kinds.Length == 0)
            {
                Debug.LogError("FlowerScatter: назначьте baseMaterial, atlas и kinds (меню компонента -> Reset)", this);
                return;
            }
            meshMaterial = MakeMaterial(null);
            cardMaterial = MakeMaterial(atlas);

            // виды = имя без _A / _B: внутри пятна растёт один вид в обоих вариантах
            var species = new List<List<Model>>();
            var index = new Dictionary<string, int>();
            foreach (var kind in kinds)
            {
                var model = Load(kind);
                if (model == null) continue;
                var key = kind.model.name;
                if (key.EndsWith("_A") || key.EndsWith("_B")) key = key.Substring(0, key.Length - 2);
                if (!index.TryGetValue(key, out int i))
                {
                    index[key] = i = species.Count;
                    species.Add(new List<Model>());
                }
                species[i].Add(model);
            }
            float total = 0;
            foreach (var s in species) total += s[0].weight;
            if (total <= 0) return;

            Physics.SyncTransforms();
            var random = new System.Random(seed);
            System.Func<float> Next = () => (float)random.NextDouble();  // 0..1
            var cells = new Dictionary<(Model, int, int), List<Matrix4x4>>();

            for (int n = 0; n < count; n++)
            {
                float x = (Next() - 0.5f) * area.x, z = (Next() - 0.5f) * area.y;
                if (Mathf.PerlinNoise(x / (patchSize * 1.7f) + seed * 0.37f, z / (patchSize * 1.7f) + 11.3f) < bareAmount) continue;
                var origin = transform.position + new Vector3(x, 100f, z);
                if (!Physics.Raycast(origin, Vector3.down, out var hit, 300f, ground, QueryTriggerInteraction.Ignore)) continue;
                if (Vector3.Angle(hit.normal, Vector3.up) > maxSlope) continue;

                // пятно с рваными краями
                int px = Mathf.FloorToInt((x + (Next() - 0.5f) * patchSize * 0.6f) / patchSize);
                int pz = Mathf.FloorToInt((z + (Next() - 0.5f) * patchSize * 0.6f) / patchSize);
                var patch = new System.Random(unchecked(px * 73856093 ^ pz * 19349663 ^ seed));
                float roll = (float)patch.NextDouble() * total;
                var chosen = species[species.Count - 1];
                foreach (var s in species)
                    if ((roll -= s[0].weight) <= 0) { chosen = s; break; }
                var model = chosen[random.Next(chosen.Count)];

                var up = Vector3.Slerp(Vector3.up, hit.normal, 0.5f);
                var rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, Next() * 360f, 0);
                var matrix = Matrix4x4.TRS(hit.point, rotation, Vector3.one * Mathf.Lerp(scale.x, scale.y, Next()));

                var cell = (model, Mathf.FloorToInt(x / CellSize), Mathf.FloorToInt(z / CellSize));
                if (!cells.TryGetValue(cell, out var list)) cells[cell] = list = new List<Matrix4x4>();
                list.Add(matrix);
            }

            foreach (var pair in cells)
                for (int start = 0; start < pair.Value.Count; start += BatchSize)
                    batches.Add(MakeBatch(pair.Key.Item1, pair.Value, start));

            if (batches.Count == 0)
                Debug.LogWarning("FlowerScatter: ничего не посеяно — нужен коллайдер под площадкой и слой в ground", this);
        }

        Batch MakeBatch(Model model, List<Matrix4x4> roots, int start)
        {
            int size = Mathf.Min(BatchSize, roots.Count - start);
            var batch = new Batch { model = model, matrices = new Matrix4x4[3][] };
            batch.bounds = new Bounds(roots[start].GetColumn(3), Vector3.zero);
            for (int lod = 0; lod < 3; lod++) batch.matrices[lod] = new Matrix4x4[size];
            for (int i = 0; i < size; i++)
            {
                var root = roots[start + i];
                batch.bounds.Encapsulate((Vector3)root.GetColumn(3));
                for (int lod = 0; lod < 3; lod++) batch.matrices[lod][i] = root * model.local[lod];
            }
            batch.bounds.Expand(2f);
            return batch;
        }

        static Model Load(FlowerKind kind)
        {
            if (kind == null || !kind.model) return null;
            var model = new Model { weight = kind.weight };
            foreach (var filter in kind.model.GetComponentsInChildren<MeshFilter>(true))
                for (int lod = 0; lod < 3; lod++)
                    if (filter.name.EndsWith("_LOD" + lod))
                    {
                        model.mesh[lod] = filter.sharedMesh;
                        model.local[lod] = filter.transform.localToWorldMatrix;
                    }
            if (model.mesh[0] && model.mesh[1] && model.mesh[2]) return model;
            Debug.LogWarning("FlowerScatter: в модели нет _LOD0/_LOD1/_LOD2: " + kind.model.name);
            return null;
        }

        Material MakeMaterial(Texture2D texture)
        {
            var material = new Material(baseMaterial) { enableInstancing = true };
            if (texture) material.SetTexture("_BaseMap", texture);
            material.SetColor("_GrassColor", grassColor);
            material.SetFloat("_Wind", wind);
            return material;
        }

        void Update()
        {
            var view = Camera.main;
            if (!view || batches.Count == 0) return;

            Vector3 p = pusher ? pusher.position : Vector3.zero;
            Shader.SetGlobalVector(PusherId, new Vector4(p.x, p.y, p.z, pusher ? pushRadius : 0));

            foreach (var batch in batches)
            {
                float distance = Mathf.Sqrt(batch.bounds.SqrDistance(view.transform.position));
                if (distance > maxDistance) continue;
                int lod = distance < lod1Distance ? 0 : distance < impostorDistance ? 1 : 2;
                var parameters = new RenderParams(lod == 2 ? cardMaterial : meshMaterial)
                {
                    worldBounds = batch.bounds,
                    layer = gameObject.layer,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true
                };
                Graphics.RenderMeshInstanced(parameters, batch.model.mesh[lod], 0, batch.matrices[lod]);
            }
        }

        void Clear()
        {
            batches.Clear();
            if (meshMaterial) Destroy(meshMaterial);
            if (cardMaterial) Destroy(cardMaterial);
        }

        void OnDestroy() => Clear();

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position, new Vector3(area.x, 1, area.y));
        }

#if UNITY_EDITOR
        // При добавлении компонента всё находится и назначается само.
        void Reset()
        {
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("flower_atlas t:Texture2D"))
            {
                atlas = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                break;
            }
            var found = new List<FlowerKind>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("Flower_ t:Model"))
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                found.Add(new FlowerKind { model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path) });
            }
            kinds = found.ToArray();

            var shader = Shader.Find("FlowerForge/Flower");
            if (!shader || !atlas) return;
            var folder = System.IO.Path.GetDirectoryName(UnityEditor.AssetDatabase.GetAssetPath(atlas));
            var target = folder.Replace('\\', '/') + "/Flower.mat";
            baseMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(target);
            if (baseMaterial) return;
            baseMaterial = new Material(shader) { enableInstancing = true };
            UnityEditor.AssetDatabase.CreateAsset(baseMaterial, target);
        }
#endif
    }
}
