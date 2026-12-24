using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws every grappling hook that is out, the local player's and the remote ones alike: the rope from the thrower's
/// hand to the hook as textured pieces of the one-block rope model (<see cref="GrappleRope.Segment"/>) along its curve,
/// and the small hook model at its point (<see cref="GrappleRope.Hook"/>). The models and skins load on the first hook
/// drawn. Built and owned by <see cref="PlayerPasses"/>; render thread only.
/// </summary>
internal sealed class GrapplePass(GL gl, RenderManager owner) : IDisposable
{
    internal const string HookModelPath = "assets/models/item/grappling_hook.bbmodel";
    internal const string RopeModelPath = "assets/models/item/grapple_rope.bbmodel";

    private (Mesh Mesh, uint Texture)? _hook;
    private (Mesh Mesh, uint Texture)? _rope;

    /// <summary>Draws the hooks of <paramref name="hooks"/>, each with the hand its rope is tied to.</summary>
    internal void Render(Camera camera, IReadOnlyList<(Vector3 Hand, GrappleLook Look)> hooks)
    {
        if (camera == null || hooks.Count == 0) return;
        _hook ??= Load(HookModelPath);
        _rope ??= Load(RopeModelPath);
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        Span<Vector3> points = stackalloc Vector3[FishingLine.Segments + 1];
        foreach (var (hand, look) in hooks)
        {
            if (!look.IsOut) continue;
            var light = owner.LightAt(look.Point);
            GrappleRope.Points(hand, look, points);
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, _rope.Value.Texture);
            for (var i = 0; i < FishingLine.Segments; i++)
                DrawSegment(points[i], points[i + 1], camera.Position, viewProj, light);
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, _hook.Value.Texture);
            Draw(_hook.Value.Mesh, GrappleRope.Hook(look.Point, points[FishingLine.Segments - 1]), viewProj, light);
        }
        owner.BindWorldTextures();
    }

    private void DrawSegment(Vector3 from, Vector3 to, Vector3 eye, in Matrix4x4 viewProj, EntityLightSample light)
    {
        var pieces = GrappleRope.Pieces(from, to, eye);
        for (var i = 0; i < pieces; i++)
        {
            var start = Vector3.Lerp(from, to, i / (float)pieces);
            var end = Vector3.Lerp(from, to, (i + 1) / (float)pieces);
            var width = GrappleRope.WidthShare(Vector3.Distance((start + end) * 0.5f, eye));
            Draw(_rope!.Value.Mesh, GrappleRope.Segment(start, end, width), viewProj, light);
        }
    }

    private void Draw(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj, EntityLightSample light)
    {
        owner.SetDrawUniforms(model, model * viewProj, 1f, light);
        mesh.Render();
    }

    private (Mesh, uint) Load(string path)
    {
        var model = HeldModel.Load(path);
        return (PlayerRig.BuildTransformedMesh(gl, model.Part, Matrix4x4.Identity),
            TextureLoader.Upload(gl, model.TexturePixels, model.TextureWidth, model.TextureHeight, srgb: true));
    }

    /// <summary>Frees the two meshes and their skins.</summary>
    public void Dispose()
    {
        foreach (var loaded in (ReadOnlySpan<(Mesh, uint)?>)[_hook, _rope])
        {
            if (loaded is not var (mesh, texture)) continue;
            mesh.Dispose();
            gl.DeleteTexture(texture);
        }
        _hook = null;
        _rope = null;
    }
}
