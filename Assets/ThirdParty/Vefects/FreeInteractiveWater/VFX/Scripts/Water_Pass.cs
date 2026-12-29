using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Vefects
{
    /// <summary>Draws one material over the whole view, or over a box. The water adds it to the renderer by itself: there is nothing to set up in the URP Renderer.</summary>
    class Water_Pass : ScriptableRenderPass
    {
        struct Box { public Material material; public Matrix4x4 matrix; public MaterialPropertyBlock block; }
        class Data { public readonly List<Box> boxes = new List<Box>(); public Material material; public Matrix4x4 matrix; public MaterialPropertyBlock block; public Mesh mesh; public int pass, texture_id; public TextureHandle source; }

        static Mesh quad, cube;
        readonly string title; readonly bool copy;
        Material material; Matrix4x4 matrix; Mesh mesh; MaterialPropertyBlock block; int texture_id; RTHandle target;

        public Water_Pass(string title, RenderPassEvent when, bool copy)
        {
            this.title = title; this.copy = copy; renderPassEvent = when; requiresIntermediateTexture = true; ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        /// <param name="texture">Name of the global texture that receives a copy of the screen. Null = no copy</param>
        /// <param name="target">Where to draw. Null = the screen</param>
        public void Setup(Material material, Mesh mesh, Matrix4x4 matrix, MaterialPropertyBlock block, string texture, RTHandle target) { this.material = material; this.mesh = mesh; this.matrix = matrix; this.block = block; this.target = target; texture_id = texture == null ? 0 : Shader.PropertyToID(texture); }

        // All the boxes of all the waters in one pass: URP breaks when more than 20 passes write on the screen
        readonly List<Box> boxes = new List<Box>(); Camera seen; int frame_seen;

        /// <summary>One more box in this pass. True = it is the first one, and the pass has to be added to the renderer.</summary>
        public bool Add(Camera camera, Material material, Matrix4x4 matrix, MaterialPropertyBlock block)
        {
            if (seen != camera || frame_seen != Time.renderedFrameCount) boxes.Clear();
            seen = camera; frame_seen = Time.renderedFrameCount; this.material = material; mesh = Cube(); target = null; texture_id = 0; boxes.Add(new Box { material = material, matrix = matrix, block = block }); return boxes.Count == 1;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame) { Record(graph, frame); boxes.Clear(); }

        void Record(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>(); if (!material || resources.isActiveTargetBackBuffer) return;
            TextureHandle color = target != null ? graph.ImportTexture(target) : resources.activeColorTexture, source = TextureHandle.nullHandle;
            if (copy)
            {
                var desc = graph.GetTextureDesc(resources.activeColorTexture); desc.name = title + " Copy"; desc.clearBuffer = false; desc.msaaSamples = MSAASamples.None; desc.bindTextureMS = false; desc.depthBufferBits = DepthBits.None;
                source = graph.CreateTexture(desc); graph.AddBlitPass(color, source, Vector2.one, Vector2.zero, passName: title + " Copy");
            }
            using (var builder = graph.AddRasterRenderPass<Data>(title, out var data))
            {
                data.material = material; data.matrix = matrix; data.mesh = mesh; data.block = block; data.pass = Mathf.Max(material.FindPass("Forward"), 0); data.source = source; data.texture_id = texture_id; data.boxes.Clear(); data.boxes.AddRange(boxes);
                builder.SetRenderAttachment(color, 0); if (copy) builder.UseTexture(source); if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture); if (resources.cameraOpaqueTexture.IsValid()) builder.UseTexture(resources.cameraOpaqueTexture);
                builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    if (d.texture_id != 0) ctx.cmd.SetGlobalTexture(d.texture_id, d.source);
                    if (d.boxes.Count == 0) ctx.cmd.DrawMesh(d.mesh, d.matrix, d.material, 0, d.pass, d.block);
                    foreach (var b in d.boxes) ctx.cmd.DrawMesh(d.mesh, b.matrix, b.material, 0, d.pass, b.block);
                });
            }
        }

        public static Mesh Cube()
        {
            if (cube) return cube;
            var points = new Vector3[8]; for (int i = 0; i < 8; i++) points[i] = new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f);
            cube = new Mesh { name = "Vefects Water Box", hideFlags = HideFlags.HideAndDontSave, vertices = points, triangles = new[] { 0, 2, 1, 1, 2, 3, 5, 7, 4, 4, 7, 6, 4, 6, 0, 0, 6, 2, 1, 3, 5, 5, 3, 7, 2, 6, 3, 3, 6, 7, 4, 0, 5, 5, 0, 1 } };
            cube.RecalculateNormals(); cube.RecalculateTangents(); return cube;
        }

        public static Mesh Quad()
        {
            if (quad) return quad;
            quad = new Mesh { name = "Vefects Water Quad", hideFlags = HideFlags.HideAndDontSave, vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            quad.RecalculateNormals(); quad.RecalculateTangents(); return quad;
        }
    }
}
