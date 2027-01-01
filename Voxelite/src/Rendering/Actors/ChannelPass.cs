using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Effects.Garden;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.UI;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The Lost Gardens' root channels: in the entity pass the tiles that turn and the root that comes to life, each from its
/// block's own model, and the arrows over the tile a click would turn; after the world's translucent surfaces the water in
/// the grooves (<see cref="ChannelWater"/>), a draw a cell so that each has its own light. Render thread only.
/// </summary>
internal sealed class ChannelPass : IDisposable
{
    // Clear of the tile's top
    private const float ArrowsLift = 0.012f;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly ChannelWater _water = new();
    private readonly Dictionary<(ushort Block, byte State), Mesh?> _cells = [];
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private Mesh? _arrows;

    internal ChannelPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    /// <summary>Draws what moves, and the arrows, which lie the other way round for a crouched player.</summary>
    internal void Render(Camera camera, ChannelEffects? effects, float time)
    {
        if (effects == null || effects.Views.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror: false);
        _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        foreach (var view in effects.Views)
        {
            for (var i = 0; i < view.Tiles.Length; i++)
                if (view.IsMoving(i))
                    Draw(CellOf(view.Live.Room.PieceBlocks[i], view.Live.StateOf(i)),
                        ChannelView.PoseOf(view.Tiles[i], view.Live.Flow[i].Offset), viewProj, view.Tiles[i]);
            if (view.Bloom is { } seconds) DrawRoot(view, seconds, viewProj);
        }
        if (effects.Aimed is { } tile) DrawArrows(tile, camera.IsSneaking, time, viewProj);
    }

    /// <summary>Gathers the water in view; whether there is any, which <see cref="RenderWater"/> then draws over this
    /// frame's copy of the scene.</summary>
    internal bool GatherWater(Camera camera, ChannelEffects? effects)
    {
        _water.Clear();
        if (effects == null || effects.Views.Count == 0) return false;
        var frustum = camera.GetViewFrustum();
        foreach (var view in effects.Views)
            if (frustum.IntersectsAABB(view.Min, view.Max)) view.AddWater(_water);
        return _water.Patches.Count > 0;
    }

    /// <summary>Draws the gathered water with the world's own water look. A groove holds a hand's breadth of it, which would
    /// be all but clear, so it colors and foams as if it were deeper.</summary>
    internal void RenderWater(Camera camera)
    {
        if (_water.Patches.Count == 0) return;
        var shader = _owner.WorldShader;
        shader.Use();
        _owner.BindWorldTextures();
        // The one other fluid of this program, a splash, sets its own (FluidSplashPass), so the values may stay
        shader.SetUniform("uWaterAbsorb", WaterRenderConfig.WaterAbsorb * WaterRenderConfig.ChannelDepthScale);
        shader.SetUniform("uWaterScatter", ColorSpace.SrgbToLinear(WaterRenderConfig.WaterScatter) * WaterRenderConfig.ChannelDepthScale);
        shader.SetUniform("uWaterFoamWidth", WaterRenderConfig.ChannelFoamWidthBlocks);
        // The mirror of the sea is never the room's: what is on screen, or nothing with reflections off
        shader.SetUniform("uWaterSsrMode", GameSettings.WaterReflections ? 2f : 0f);
        _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(_water.Vertices), BufferUsageARB.StreamDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, CollectionsMarshal.AsSpan(_water.Indices), BufferUsageARB.StreamDraw);
        var viewProj = camera.GetViewProjection();
        foreach (var patch in _water.Patches)
        {
            var model = Matrix4x4.CreateScale(1f, 1f / ChannelWater.HeightSteps, 1f) * Matrix4x4.CreateTranslation(patch.Origin);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(AboveOf(patch.Origin)));
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, (uint)patch.IndexCount, DrawElementsType.UnsignedInt,
                    (void*)(patch.FirstIndex * sizeof(uint)));
            }
        }
        _gl.BindVertexArray(0);
    }

    // Grown and leaning from its foot
    private void DrawRoot(ChannelView view, float seconds, in Matrix4x4 viewProj)
    {
        var (isGreen, scale, lean) = ChannelView.RootAt(seconds);
        var pose = Matrix4x4.CreateTranslation(0f, 0.5f, 0f) * Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationZ(lean)
                   * Matrix4x4.CreateTranslation(view.Root + new Vector3(0.5f, 0f, 0.5f));
        Draw(CellOf(GardenPuzzleBlocks.WitheredRoot, (byte)(isGreen ? 1 : 0)), pose, viewProj, view.Root);
    }

    // Rocking the way the tile would go
    private void DrawArrows(Vector3 tile, bool isBack, float time, in Matrix4x4 viewProj)
    {
        _arrows ??= Primitives.CreateFlatQuad(_gl, Rgba.White, UvRect.Tile(TextureAtlas.TileOf("garden_channel_arrows")));
        var way = isBack ? -1f : 1f;
        var pose = Matrix4x4.CreateScale(way, 1f, 1f) * Matrix4x4.CreateRotationY(-way * (0.1f + 0.1f * MathF.Sin(time * 3f)))
                   * Matrix4x4.CreateTranslation(tile + new Vector3(0.5f, 1f + ArrowsLift, 0.5f));
        Draw(_arrows, pose, viewProj, tile);
    }

    private void Draw(Mesh? mesh, in Matrix4x4 model, in Matrix4x4 viewProj, Vector3 cell)
    {
        if (mesh == null) return;
        _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(AboveOf(cell)));
        mesh.Render();
    }

    // The middle of the cell over a cell, whose light falls on it
    private static Vector3 AboveOf(Vector3 cell) => cell + new Vector3(0.5f, 1.5f, 0.5f);

    private Mesh? CellOf(ushort block, byte state)
    {
        if (_cells.TryGetValue((block, state), out var mesh)) return mesh;
        return _cells[(block, state)] =
            BlockType.ById[block]?.ModelForState(state) is { } baked ? Primitives.CreateBlockModel(_gl, baked) : null;
    }

    /// <summary>Frees the meshes and the water's buffers.</summary>
    public void Dispose()
    {
        foreach (var mesh in _cells.Values) mesh?.Dispose();
        _arrows?.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
