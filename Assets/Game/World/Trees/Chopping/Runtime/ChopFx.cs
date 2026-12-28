using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KAVS.World.Trees.Chopping
{
    public enum ChopShape { Chip, Leaf, Petal, Needle, Fiber, Frond, Dust }

    /// <summary>
    /// One pooled particle system per shape. Particles are tiny opaque meshes: no alpha overdraw,
    /// and they shrink away instead of popping.
    /// </summary>
    public static class ChopFx
    {
        private static readonly ParticleSystem[] Systems = new ParticleSystem[7];
        private static GameObject _root;

        public static ChopShape FoliageShape(FoliageKind kind)
        {
            switch (kind)
            {
                case FoliageKind.Petals: return ChopShape.Petal;
                case FoliageKind.Needles: return ChopShape.Needle;
                case FoliageKind.Fronds: return ChopShape.Frond;
                default: return ChopShape.Leaf;
            }
        }

        /// <summary>Palms throw fibres where other trees throw chips.</summary>
        public static ChopShape ChipShape(TreeProfile p) =>
            p.barkPattern == BarkPattern.Rings ? ChopShape.Fiber : ChopShape.Chip;

        public static void Burst(ChopShape shape, Vector3 position, float radius, int count, Color a, Color b,
                                 Vector3 push, float speed, float size)
        {
            if (count <= 0) return;
            var system = Get(shape);
            bool dust = shape == ChopShape.Dust;
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 scatter = Random.insideUnitSphere;
                e.position = position + scatter * radius;
                Vector3 velocity = Random.onUnitSphere;
                velocity.y = Mathf.Abs(velocity.y) * (dust ? 0.35f : 1f);
                e.velocity = (velocity + push) * (speed * Random.Range(0.5f, 1.15f));
                e.startColor = Color.Lerp(a, b, Random.value);
                e.startSize = size * Random.Range(0.7f, 1.3f);
                e.startLifetime = Lifetime(shape) * Random.Range(0.8f, 1.2f);
                e.rotation3D = Random.insideUnitSphere * 180f;
                e.angularVelocity3D = Random.insideUnitSphere * Spin(shape);
                system.Emit(e, 1);
            }
        }

        public static void Override(ParticleSystem prefab, Vector3 position, Vector3 direction)
        {
            var rotation = direction.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(direction) : Quaternion.identity;
            var instance = Object.Instantiate(prefab, position, rotation);
            instance.Play();
            var main = instance.main;
            Object.Destroy(instance.gameObject, main.duration + main.startLifetime.constantMax + 0.5f);
        }

        private static float Lifetime(ChopShape s)
        {
            switch (s)
            {
                case ChopShape.Leaf: return 1.5f;
                case ChopShape.Petal: return 1.9f;
                case ChopShape.Frond: return 1.6f;
                case ChopShape.Dust: return 0.7f;
                default: return 1f;
            }
        }

        private static float Spin(ChopShape s) => s == ChopShape.Dust ? 40f : s == ChopShape.Chip || s == ChopShape.Fiber ? 520f : 240f;

        private static ParticleSystem Get(ChopShape shape)
        {
            int i = (int)shape;
            if (Systems[i] != null) return Systems[i];
            if (_root == null) _root = new GameObject("ChopFx");

            var go = new GameObject(shape.ToString());
            go.transform.SetParent(_root.transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;
            main.startRotation3D = true;
            main.gravityModifier = Gravity(shape);
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = system.emission;
            emission.enabled = false;
            var area = system.shape;
            area.enabled = false;

            var limit = system.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 100f;
            limit.drag = Drag(shape);
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;

            var overLife = system.sizeOverLifetime;
            overLife.enabled = true;
            var curve = shape == ChopShape.Dust
                ? new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f))
                : new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f));
            overLife.size = new ParticleSystem.MinMaxCurve(1f, curve);

            if (shape == ChopShape.Leaf || shape == ChopShape.Petal || shape == ChopShape.Frond)
            {
                var noise = system.noise;
                noise.enabled = true;
                noise.strength = shape == ChopShape.Petal ? 0.55f : 0.35f;
                noise.frequency = 0.6f;
                noise.scrollSpeed = 0.3f;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.mesh = ShapeMesh(shape);
            renderer.sharedMaterial = ChopAssets.Particle;
            renderer.enableGPUInstancing = false;       // bakes the particle colour into vertex colours
            renderer.applyActiveColorSpace = false;     // the shader converts sRGB itself
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
            });

            system.Play();
            Systems[i] = system;
            return system;
        }

        private static float Gravity(ChopShape s)
        {
            switch (s)
            {
                case ChopShape.Chip: return 1.3f;
                case ChopShape.Fiber: return 0.8f;
                case ChopShape.Needle: return 0.6f;
                case ChopShape.Leaf: return 0.28f;
                case ChopShape.Frond: return 0.25f;
                case ChopShape.Petal: return 0.14f;
                default: return -0.02f;
            }
        }

        private static float Drag(ChopShape s)
        {
            switch (s)
            {
                case ChopShape.Chip: return 0.5f;
                case ChopShape.Fiber: return 1.3f;
                case ChopShape.Needle: return 1.2f;
                case ChopShape.Dust: return 3f;
                default: return 2f;
            }
        }

        private static Mesh ShapeMesh(ChopShape shape) => ChopMeshes.Particle(shape).ToMesh("Fx_" + shape);
    }
}
