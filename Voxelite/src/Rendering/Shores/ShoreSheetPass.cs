using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Water.Shores;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Shores;

/// <summary>
/// Draws the thin sheet a wave spills over the level land of a shore and throws up its walls: a quad on every block one can reach
/// (<see cref="ShoreTile.Washed"/>, <see cref="ShoreTile.Walls"/>), out of which the world shader (<c>uShoreSheet</c>) cuts what the
/// running wave covers, and the drops a strong one throws off a wall, which it moves. Render thread only.
/// </summary>
internal sealed class ShoreSheetPass : IDisposable
{
    // Drops a block of wall can throw
    private const int DropsAWall = 4;

    // Pieces a block's width of a thick sheet is cut into, whose corners the vertex stage raises into its round front
    private const int ThickPieces = 4;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly List<Vertex> _vertices = [];
    private readonly List<uint> _indices = [];
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private Vector3 _origin;
    private int _version = -1;

    internal ShoreSheetPass(GL gl, RenderManager owner)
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

    /// <summary>Whether <see cref="Render"/> has anything to draw this frame. From under the surface no sheet shows.</summary>
    internal bool IsWaiting(Camera camera)
    {
        if (camera.IsEyeInWater) return false;
        const float reach = ShoreConfig.FadeFarBlocks + ShoreSolver.Tile;
        var eye = new Vector2(camera.RenderEye.X, camera.RenderEye.Z);
        foreach (var tile in _owner.Shores.Field.All)
            if (tile.Washed.Count + tile.Walls.Count > 0
                && Vector2.DistanceSquared(new Vector2(tile.X + 0.5f, tile.Z + 0.5f) * ShoreSolver.Tile, eye) < reach * reach)
                return true;
        return false;
    }

    /// <summary>Draws the sheets over this frame's copy of the scene, which they refract.</summary>
    internal void Render(Camera camera)
    {
        _gl.BindVertexArray(_vao);
        if (_version != _owner.Shores.Field.Version) Rebuild(camera.RenderEye);
        if (_indices.Count > 0)
        {
            var shader = _owner.WorldShader;
            shader.Use();
            _owner.BindWorldTextures();
            // As for the splashes (FluidSplashPass): the root channels set their own before each of their draws
            shader.SetUniform("uWaterAbsorb", WaterRenderConfig.WaterAbsorb);
            shader.SetUniform("uWaterScatter", ColorSpace.SrgbToLinear(WaterRenderConfig.WaterScatter));
            shader.SetUniform("uWaterSsrMode", GameSettings.WaterReflections ? 2f : 0f);
            shader.SetUniform("uShoreSheet", 1);
            _owner.SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
            var model = Matrix4x4.CreateTranslation(_origin);
            _owner.SetDrawUniforms(model, model * camera.GetViewProjection(), 1f, EntityLightSample.Default);
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, (uint)_indices.Count, DrawElementsType.UnsignedInt, null);
            }

            shader.SetUniform("uShoreSheet", 0);
        }

        _gl.BindVertexArray(0);
    }

    private void Rebuild(Vector3 eye)
    {
        var field = _owner.Shores.Field;
        _version = field.Version;
        _vertices.Clear();
        _indices.Clear();
        _origin = new Vector3(MathF.Floor(eye.X), MathF.Floor(eye.Y), MathF.Floor(eye.Z));
        foreach (var tile in field.All)
        {
            var corner = new Vector3(tile.X, 0f, tile.Z) * ShoreSolver.Tile;
            foreach (var (column, level, fluid) in tile.Washed)
                AddTop(corner + new Vector3(column / ShoreSolver.Tile, level + 1, column % ShoreSolver.Tile), fluid);
            foreach (var wall in tile.Walls)
                AddWall(corner + new Vector3(wall.X, wall.Level, wall.Z), wall);
        }

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(_vertices), BufferUsageARB.DynamicDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, CollectionsMarshal.AsSpan(_indices), BufferUsageARB.DynamicDraw);
    }

    private ushort LayerOf(byte fluid) => BlockType.ById[_owner.Shores.Field.Fluids.Profiles[fluid].Block].Top;

    // The sheet on the top of the cell under `corner`
    private void AddTop(Vector3 corner, byte fluid) =>
        AddSheet(corner + new Vector3(0f, ShoreConfig.SheetLiftBlocks, 0f), Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, fluid,
            _owner.LightAt(corner + new Vector3(0.5f)));

    // A quad for a film, a grid of them for a thick sheet. One that `endsThin` has no thickness at its far end, where it meets
    // the sheet on the wall's top. The red byte carries how much of its thickness a corner has
    private void AddSheet(Vector3 corner, Vector3 u, Vector3 v, Vector3 normal, byte fluid, in EntityLightSample light,
        bool endsThin = false)
    {
        var layer = LayerOf(fluid);
        if (_owner.Shores.Field.Fluids.Profiles[fluid].Profile.Thickness <= 0f)
        {
            AddQuad(corner, u, v, normal, layer, light);
            return;
        }

        var rows = (int)MathF.Ceiling(v.Length() * ThickPieces);
        var first = (uint)_vertices.Count;
        for (var row = 0; row <= rows; row++)
        for (var i = 0; i <= ThickPieces; i++)
        {
            float a = i / (float)ThickPieces, b = row / (float)rows;
            var red = (byte)(endsThin && row == rows ? 0 : 255);
            _vertices.Add(new Vertex(corner - _origin + u * a + v * b, red, 255, 255, Vertex.FluidAlpha, new Vector2(a, b), layer,
                light.Sun, light.Block, normal, tint: light.Tint));
        }

        const uint across = ThickPieces + 1;
        for (var row = 0u; row < rows; row++)
        for (var i = 0u; i < ThickPieces; i++)
        {
            var at = first + row * across + i;
            _indices.AddRange([at, at + 1, at + across + 1, at, at + across + 1, at + across]);
        }
    }

    // The sheet up a wall from under the surface, the one on its top, and its drops. `cell` is the corner of the fluid's cell
    private void AddWall(Vector3 cell, in ShoreWall wall)
    {
        var way = new Vector3(wall.WayX, 0f, wall.WayZ);
        var along = new Vector3(MathF.Abs(way.Z), 0f, MathF.Abs(way.X));
        var foot = cell + Vector3.Max(way, Vector3.Zero) - way * ShoreConfig.SheetLiftBlocks;
        var light = _owner.LightAt(cell + new Vector3(0.5f, 1.5f, 0.5f));
        var bottom = foot + new Vector3(0f, 0.6f, 0f);
        AddSheet(bottom, along, new Vector3(0f, wall.IsLow ? 1.4f + ShoreConfig.SheetLiftBlocks : 2.4f, 0f), -way, wall.Fluid, light,
            endsThin: wall.IsLow);
        if (wall.HasTop) AddTop(cell + way + new Vector3(0f, 2f, 0f), wall.Fluid);
        var layer = LayerOf(wall.Fluid);
        for (var i = 0; i < DropsAWall; i++)
        {
            var at = foot + along * ((i + 0.5f) / DropsAWall) + Vector3.UnitY;
            // All four corners in one place: the shader spreads them. Red tells the drops apart, no blue tells them from the sheet
            AddQuad(at, Vector3.Zero, Vector3.Zero, -way, layer, light, new Rgba((byte)(i * 60 + 20), 255, 0, Vertex.FluidAlpha));
        }
    }

    private void AddQuad(Vector3 corner, Vector3 u, Vector3 v, Vector3 normal, ushort layer, in EntityLightSample light, Rgba? color = null)
    {
        var first = (uint)_vertices.Count;
        for (var i = 0; i < 4; i++)
        {
            float a = i is 1 or 2 ? 1f : 0f, b = i >> 1;
            var c = color ?? new Rgba(255, 255, 255, Vertex.FluidAlpha);
            _vertices.Add(new Vertex(corner - _origin + u * a + v * b, c.R, c.G, c.B, c.A, new Vector2(a, b), layer, light.Sun,
                light.Block, normal, tint: light.Tint));
        }

        _indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    /// <summary>Frees the buffers.</summary>
    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
