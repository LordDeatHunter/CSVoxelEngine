using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// Draws every grappling hook that is out, the local player's and the remote ones alike: the rope from the thrower's
/// hand to the hook as textured pieces of the hook's one-block rope model (<see cref="GrappleRope.Segment"/>) along its
/// curve, and its small hook model at its point (<see cref="GrappleRope.Hook"/>), each as its item names them
/// (<see cref="GrappleProfile"/>). Built and owned by <see cref="PlayerPasses"/>; render thread only.
/// </summary>
internal sealed class GrapplePass(ModelMeshes models, RenderManager owner)
{
    /// <summary>One hook to draw: the hand its rope is tied to, where it is and what it is (null for one whose item is not
    /// known, drawn as the plain one).</summary>
    internal readonly record struct DrawnHook(Vector3 Hand, GrappleLook Look, GrappleProfile? Hook);

    /// <summary>Draws the hooks of <paramref name="hooks"/>.</summary>
    internal void Render(Camera camera, IReadOnlyList<DrawnHook> hooks)
    {
        if (camera == null || hooks.Count == 0) return;
        owner.WorldShader.Use();
        owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        Span<Vector3> points = stackalloc Vector3[FishingLine.Segments + 1];
        foreach (var (hand, look, profile) in hooks)
        {
            if (!look.IsOut) continue;
            var rope = models.Get(profile?.RopeModel ?? GrappleProfile.DefaultRopeModel);
            var hook = models.Get(profile?.HookModel ?? GrappleProfile.DefaultHookModel);
            var light = owner.LightAt(look.Point);
            GrappleRope.Points(hand, look, points);
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, rope.Texture);
            for (var i = 0; i < FishingLine.Segments; i++)
                DrawSegment(rope.Mesh, points[i], points[i + 1], camera.Position, viewProj, light);
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, hook.Texture);
            Draw(hook.Mesh, GrappleRope.Hook(look.Point, points[FishingLine.Segments - 1]), viewProj, light);
        }
        owner.BindWorldTextures();
    }

    private void DrawSegment(Mesh rope, Vector3 from, Vector3 to, Vector3 eye, in Matrix4x4 viewProj,
        EntityLightSample light)
    {
        var pieces = GrappleRope.Pieces(from, to, eye);
        for (var i = 0; i < pieces; i++)
        {
            var start = Vector3.Lerp(from, to, i / (float)pieces);
            var end = Vector3.Lerp(from, to, (i + 1) / (float)pieces);
            var width = GrappleRope.WidthShare(Vector3.Distance((start + end) * 0.5f, eye));
            Draw(rope, GrappleRope.Segment(start, end, width), viewProj, light);
        }
    }

    private void Draw(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj, EntityLightSample light)
    {
        owner.SetDrawUniforms(model, model * viewProj, 1f, light);
        mesh.Render();
    }
}
