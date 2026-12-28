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
/// Draws the thin sheet a wave spills over the level land of a shore: a quad on every block one can reach
/// (<see cref="ShoreTile.Washed"/>), out of which the world shader (<c>uShoreSheet</c>) cuts what the running wave covers. Render
/// thread only.
/// </summary>
internal sealed class ShoreSheetPass : IDisposable
{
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
            if (tile.Washed.Count > 0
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
            // Over the land by the model alone: a whole height in the vertices keeps the open water's swell off them
            var model = Matrix4x4.CreateTranslation(_origin + new Vector3(0f, ShoreConfig.SheetLiftBlocks, 0f));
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
        foreach (var (column, level, fluid) in tile.Washed)
            AddQuad(new Vector3(tile.X * ShoreSolver.Tile + column / ShoreSolver.Tile, level + 1,
                tile.Z * ShoreSolver.Tile + column % ShoreSolver.Tile), BlockType.ById[field.Fluids.Profiles[fluid].Block].Top);

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, CollectionsMarshal.AsSpan(_vertices), BufferUsageARB.DynamicDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<uint>(BufferTargetARB.ElementArrayBuffer, CollectionsMarshal.AsSpan(_indices), BufferUsageARB.DynamicDraw);
    }

    private void AddQuad(Vector3 corner, ushort layer)
    {
        var light = _owner.LightAt(corner + new Vector3(0.5f));
        var first = (uint)_vertices.Count;
        for (var i = 0; i < 4; i++)
        {
            // (0,0), (0,1), (1,1), (1,0): counterclockwise from above
            float x = i >> 1, z = i is 1 or 2 ? 1f : 0f;
            _vertices.Add(new Vertex(corner - _origin + new Vector3(x, 0f, z), 255, 255, 255, Vertex.FluidAlpha, new Vector2(x, z), layer,
                light.Sun, light.Block, Vector3.UnitY, tint: light.Tint));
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
