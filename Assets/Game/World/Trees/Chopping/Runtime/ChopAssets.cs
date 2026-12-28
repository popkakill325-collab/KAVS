using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KAVS.World.Trees.Chopping
{
    /// <summary>The materials of one tree type.</summary>
    internal sealed class SurfaceSet
    {
        public Material bark, end, split;
        public Material[] leaves;   // three fixed shades between the two foliage colours

        public Material[] Wood(int subMeshes) =>
            subMeshes >= 3 ? new[] { bark, end, split } : subMeshes == 2 ? new[] { bark, end } : new[] { bark };

        public Material Leaf => leaves[Random.Range(0, leaves.Length)];
        public bool Alive => bark != null && end != null && split != null && leaves[0] != null;
    }

    /// <summary>Materials, textures, physics material and shared meshes, created once and reused.</summary>
    internal static class ChopAssets
    {
        private const int TextureSize = 256;   // runtime fallback; the editor bake makes 512

        private static Shader _shader, _leafShader;
        private static Material _particle;
        private static PhysicsMaterial _wood;
        private static readonly Dictionary<TreeProfile, SurfaceSet> Sets = new Dictionary<TreeProfile, SurfaceSet>();
        // generated materials by the colours that went into them, so colour variants of a species share
        private static readonly Dictionary<string, Material> Generated = new Dictionary<string, Material>();
        private static readonly Mesh[] Sprigs = new Mesh[4];
        private static readonly Mesh[] Branches = new Mesh[4];

        private static Material NewMaterial(string name)
        {
            if (_shader == null) _shader = Shader.Find("KAVS/World/Trees/Chopping/PBR");
            return new Material(_shader) { name = name, enableInstancing = true };
        }

        private static Texture2D Texture(Color32[] pixels, int size, bool linear, TextureWrapMode wrap, string name)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = name, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            t.SetPixels32(pixels);
            t.Apply(true, true);
            return t;
        }

        private static Texture2D[] Textures(PbrMaps maps, TextureWrapMode wrap, string name) => new[]
        {
            Texture(maps.albedo, maps.size, false, wrap, name + "_Albedo"),
            Texture(maps.normal, maps.size, true, wrap, name + "_Normal"),
            Texture(maps.mask, maps.size, true, wrap, name + "_Mask")
        };

        private static Material Surface(Texture2D[] maps, string name)
        {
            var m = NewMaterial(name);
            m.SetTexture("_BaseMap", maps[0]);
            m.SetTexture("_BumpMap", maps[1]);
            m.SetTexture("_MaskMap", maps[2]);
            return m;
        }

        private static Material Shared(string key, System.Func<Material> make)
        {
            if (!Generated.TryGetValue(key, out var m) || m == null) Generated[key] = m = make();
            return m;
        }

        private static string Key(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Mesh particles: colour from vertices, no maps.</summary>
        public static Material Particle
        {
            get
            {
                if (_particle == null)
                {
                    _particle = NewMaterial("ChopParticle");
                    _particle.SetFloat("_BumpScale", 0f);
                    _particle.SetFloat("_Smoothness", 0.15f);
                }
                return _particle;
            }
        }

        /// <summary>Profile materials where given, generated PBR maps everywhere else.</summary>
        public static SurfaceSet Surfaces(TreeProfile p)
        {
            if (Sets.TryGetValue(p, out var set) && set.Alive) return set;
            string wood = p.barkPattern + Key(p.bark) + Key(p.sapwood) + Key(p.ring) + Key(p.core);
            set = new SurfaceSet
            {
                bark = p.barkMaterial != null ? p.barkMaterial : Shared("Bark" + p.barkPattern + Key(p.bark), () =>
                    Surface(Textures(ChopSurfaces.Bark(p, TextureSize), TextureWrapMode.Repeat, p.matchName + "_Bark"), p.matchName + "_Bark")),
                end = p.endGrainMaterial != null ? p.endGrainMaterial : Shared("End" + wood, () =>
                    Surface(Textures(ChopSurfaces.EndGrain(p, TextureSize), TextureWrapMode.Clamp, p.matchName + "_End"), p.matchName + "_End")),
                split = p.splitMaterial != null ? p.splitMaterial : Shared("Split" + wood, () =>
                    Surface(Textures(ChopSurfaces.SplitGrain(p, TextureSize), TextureWrapMode.Repeat, p.matchName + "_Split"), p.matchName + "_Split")),
                leaves = new Material[3]
            };
            if (_leafShader == null) _leafShader = Shader.Find("KAVS/World/Trees/Chopping/Leaf");
            for (int i = 0; i < set.leaves.Length; i++)
            {
                Color tint = Color.Lerp(p.foliageA, p.foliageB, i * 0.5f);
                set.leaves[i] = Shared("Leaf" + Key(tint), () =>
                {
                    var m = new Material(_leafShader) { name = p.matchName + "_Leaf", enableInstancing = true };
                    m.SetColor("_Tint", tint);
                    return m;
                });
            }
            Sets[p] = set;
            return set;
        }

        private static readonly string[] LeafLighting =
            { "_LeafPBR", "_LeafSmoothness", "_LeafWrap", "_ShadowStrength", "_Translucency" };

        public static void MatchFoliage(TreeProfile p, Material crown)
        {
            foreach (var leaf in Surfaces(p).leaves)
                foreach (var name in LeafLighting)
                    if (crown.HasProperty(name)) leaf.SetFloat(name, crown.GetFloat(name));
        }

        public static PhysicsMaterial Wood
        {
            get
            {
                if (_wood == null)
                    _wood = new PhysicsMaterial("ChopWood")
                    {
                        bounciness = 0f, dynamicFriction = 0.8f, staticFriction = 0.9f,
                        bounceCombine = PhysicsMaterialCombine.Minimum, frictionCombine = PhysicsMaterialCombine.Maximum
                    };
                return _wood;
            }
        }

        public static Mesh Sprig(FoliageKind kind)
        {
            int i = (int)kind;
            if (Sprigs[i] == null) Sprigs[i] = ChopMeshes.Sprig(kind).ToMesh("Sprig_" + kind);
            return Sprigs[i];
        }

        public static Mesh Branch(FoliageKind kind)
        {
            int i = (int)kind;
            if (Branches[i] == null) Branches[i] = ChopMeshes.Branch(kind).ToMesh("Branch_" + kind);
            return Branches[i];
        }

        public static MeshRenderer AddMesh(GameObject go, Mesh mesh, params Material[] materials)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            // PBR needs ambient light and reflections from the scene's probes
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            return r;
        }

        /// <summary>Tags are optional: missing ones are simply not applied.</summary>
        public static void TryTag(GameObject go, string tag)
        {
            try { go.tag = tag; }
            catch (UnityException) { }
        }
    }
}
