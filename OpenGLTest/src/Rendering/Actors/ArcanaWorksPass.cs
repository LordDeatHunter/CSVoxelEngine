using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Stations;
using VoxelEngine.Player;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The arcana works' draws in the entity pass, before the blended glass: every alembic's gas layers inside its glass
/// (the <c>arcana/fx/gas</c> strip on the sides and the top, its <c>gas_top</c> strip as each layer's rolling surface,
/// each multiplied by its aspect's color and turned by a stir's swirl), and on every orb table the orb it shows (the
/// orb's own item mesh, and while one fills the <c>orb_fill</c> level in its aspect's color over both faces of the
/// empty orb). The gas glows a little of its own, so it reads in a dark room. Owns the strips' array texture and its
/// dynamic quads, drawn with the bubble program (an array sprite, a per-vertex layer and tint, alpha discard, fog);
/// the world program and the item meshes stay <see cref="RenderManager"/>'s. Render thread only.
/// </summary>
internal sealed class ArcanaWorksPass : IDisposable
{
    private const string GasPath = "assets/textures/arcana/fx/gas.png";
    private const string GasTopPath = "assets/textures/arcana/fx/gas_top.png";

    // The strips' frames side by side, 64 texels square; each layer of the array is one frame (gas, then gas_top, then the
    // orb fill levels scaled up from 32 to fill a slice)
    private const int Frame = 64;
    private const int GasFrames = 16;
    private const float SecondsPerFrame = 0.25f;
    private const int TopBase = GasFrames;
    private const int FillBase = 2 * GasFrames;

    // Texture repeats per block: the strips are drawn at the block density, 32 texels a block
    private const float UvPerBlock = 32f / Frame;

    // How much brighter than its color the gas glows, and the share of its light that is its own
    private const float GasGlow = 0.95f;

    // The rolling surface: rows of gas_top above a layer's top, up to the fully opaque row
    private const float SurfaceRowsAbove = 8f / 32f;
    private const float SurfaceRow = 38f / Frame;

    private const float OrbSize = 0.42f;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly Shader _shader;
    private readonly uint _texture;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly List<Vertex> _vertices = new(1024);
    private readonly List<uint> _indices = new(1536);
    private int _vertexCapacity;
    private int _indexCapacity;

    // The stir count each alembic showed last, and when its newest swirl began (render-side only)
    private readonly Dictionary<(int X, int Y, int Z), (int Stirs, float Start)> _swirls = new();

    // The gas each alembic shows, easing toward what its glass holds (render-side only), and the clock it last eased at
    private readonly Dictionary<(int X, int Y, int Z), GasLayerEase> _eases = new();
    private readonly List<GasLayerEase.Layer> _target = [];
    private float _lastTime = float.NaN;

    internal ArcanaWorksPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/bubble-particle-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/bubble-particle-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSprite", 0);
        _texture = LoadStrips(gl);
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    private static uint LoadStrips(GL gl)
    {
        var layers = new List<byte[]>();
        foreach (var path in new[] { GasPath, GasTopPath })
        {
            var image = Load(path);
            for (var f = 0; f < GasFrames; f++)
                layers.Add(TextureLoader.CropFrame(image.Data, image.Width, image.Height, GasFrames, 1, f));
        }
        var fill = Load(OrbFillFrames.SheetPath);
        for (var f = 0; f < OrbFillFrames.Frames; f++)
            layers.Add(ScaleUp(TextureLoader.CropFrame(fill.Data, fill.Width, fill.Height, OrbFillFrames.Frames, 1, f),
                fill.Height));
        return TextureLoader.UploadArray(gl, layers, Frame, Frame, srgb: true);
    }

    private static ImageResult Load(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
    }

    // A square frame of side `size` scaled to Frame by whole texels
    private static byte[] ScaleUp(byte[] rgba, int size)
    {
        var factor = Frame / size;
        var scaled = new byte[Frame * Frame * 4];
        for (var y = 0; y < Frame; y++)
        for (var x = 0; x < Frame; x++)
            System.Buffer.BlockCopy(rgba, ((y / factor) * size + x / factor) * 4, scaled, (y * Frame + x) * 4, 4);
        return scaled;
    }

    /// <summary>Draws the gas of every alembic and the orb on every orb table in view.</summary>
    internal void Render(Camera camera, ArcanaWorks works, float timeSeconds)
    {
        if (works.Alembics.All.Count == 0 && works.OrbTables.All.Count == 0) return;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        var frame = (int)(timeSeconds / SecondsPerFrame) % GasFrames;
        var seconds = float.IsNaN(_lastTime) ? 0f : Math.Clamp(timeSeconds - _lastTime, 0f, 0.25f);
        _lastTime = timeSeconds;
        _vertices.Clear();
        _indices.Clear();
        Forget(works.Alembics.All);
        foreach (var (cell, state) in works.Alembics.All)
        {
            var ease = Ease(cell, state, seconds);
            var origin = new Vector3(cell.X, cell.Y, cell.Z);
            if (ease.Layers.Count == 0 || !StationPasses.InView(frustum, origin + Vector3.UnitY)) continue;
            AddColumn(origin, ease.Layers, Swirl(cell, state.Stirs, timeSeconds), frame);
        }
        DrawOrbs(works.OrbTables, frustum, viewProj, camera.RenderEye);
        Flush(viewProj, camera.RenderEye);
    }

    // The column's turn now, starting a swirl when the alembic's stir count moved on since it was last seen
    private float Swirl((int X, int Y, int Z) cell, int stirs, float now)
    {
        if (!_swirls.TryGetValue(cell, out var seen))
        {
            _swirls[cell] = (stirs, float.NegativeInfinity);
            return 0f;
        }
        if (seen.Stirs != stirs) _swirls[cell] = seen = (stirs, now);
        return GasLayout.SwirlAngle(now - seen.Start);
    }

    // Drops the easing and swirl of alembics no longer tracked, so one standing there again starts at its true gas
    private void Forget(IReadOnlyDictionary<(int X, int Y, int Z), AlembicState> alembics)
    {
        if (_eases.Count == alembics.Count) return;
        foreach (var cell in new List<(int X, int Y, int Z)>(_eases.Keys))
            if (!alembics.ContainsKey(cell))
            {
                _eases.Remove(cell);
                _swirls.Remove(cell);
            }
    }

    // The alembic's drawn gas, eased toward its glass's layers (their aspect colors and heights) by `seconds`
    private GasLayerEase Ease((int X, int Y, int Z) cell, AlembicState state, float seconds)
    {
        if (!_eases.TryGetValue(cell, out var ease)) _eases[cell] = ease = new GasLayerEase();
        var layers = state.Gas.Layers;
        var amounts = new int[layers.Count];
        for (var i = 0; i < amounts.Length; i++) amounts[i] = layers[i].Amount;
        var heights = GasLayout.Heights(amounts, state.Gas.Capacity);
        _target.Clear();
        for (var i = 0; i < layers.Count; i++)
            _target.Add(new GasLayerEase.Layer(Linear(layers[i].Gas.Aspect), heights[i].Bottom, heights[i].Top));
        ease.Update(_target, seconds);
        return ease;
    }

    private void AddColumn(Vector3 origin, IReadOnlyList<GasLayerEase.Layer> layers, float angle, int frame)
    {
        var at = Matrix4x4.CreateTranslation(origin);
        // The swirl turns the gas inside its box: the sides' strip runs round, the top's turns about the middle
        var shift = angle / MathF.Tau * 4f * (GasLayout.Max - GasLayout.Min) * UvPerBlock;
        for (var i = 0; i < layers.Count; i++)
        {
            var (linear, bottom, top) = layers[i];
            var color = Rgba.FromFloat(MathF.Min(1f, linear.X), MathF.Min(1f, linear.Y), MathF.Min(1f, linear.Z), 1f);
            AddBoxSides(at, bottom, top, 0f, color, (ushort)frame, 0f, shift);
            if (i == layers.Count - 1)
                AddTop(at, top, color, (ushort)frame, angle);
            // The rolling surface rises over the layer above it, or into the empty glass over the top layer
            var above = i + 1 < layers.Count ? layers[i + 1].Top : GasLayout.Ceiling;
            var band = MathF.Min(SurfaceRowsAbove, above - top);
            if (band > 0f) AddSurface(at, top, band, color, (ushort)(TopBase + frame), shift);
        }
    }

    // The aspect's color in linear light, a little glowing
    private static Vector3 Linear(ArcanaAspect aspect) => ColorSpace.SrgbToLinear(aspect.ColorSrgb) * GasGlow;

    private static Rgba Tint(ArcanaAspect aspect)
    {
        var linear = Linear(aspect);
        return Rgba.FromFloat(MathF.Min(1f, linear.X), MathF.Min(1f, linear.Y), MathF.Min(1f, linear.Z), 1f);
    }

    // The four sides of the chamber box between two heights, the strip's v following the height; out pushes them past
    // the chamber's sides (the surface band over the layer above)
    private void AddBoxSides(in Matrix4x4 turn, float bottom, float top, float out_, Rgba color, ushort layer,
        float vShift, float uShift)
    {
        float lo = GasLayout.Min - out_, hi = GasLayout.Max + out_;
        Span<(Vector3 A, Vector3 B)> sides =
        [
            (new Vector3(hi, 0f, lo), new Vector3(lo, 0f, lo)), // north, seen from -Z
            (new Vector3(lo, 0f, hi), new Vector3(hi, 0f, hi)), // south
            (new Vector3(lo, 0f, lo), new Vector3(lo, 0f, hi)), // west
            (new Vector3(hi, 0f, hi), new Vector3(hi, 0f, lo)), // east
        ];
        foreach (var (a, b) in sides)
        {
            var u0 = (a.X + a.Z) * UvPerBlock + uShift;
            var u1 = u0 + (hi - lo) * UvPerBlock;
            var v0 = vShift - top * UvPerBlock;
            var v1 = vShift - bottom * UvPerBlock;
            Quad(turn, a with { Y = bottom }, a with { Y = top }, b with { Y = top }, b with { Y = bottom },
                new Vector2(u0, v1), new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), color, layer);
        }
    }

    private void AddTop(in Matrix4x4 turn, float top, Rgba color, ushort layer, float angle)
    {
        float lo = GasLayout.Min, hi = GasLayout.Max;
        var spin = Matrix3x2.CreateRotation(angle, new Vector2(0.5f));
        Vector2 Uv(float x, float z) => Vector2.Transform(new Vector2(x, z), spin) * UvPerBlock;
        Quad(turn, new Vector3(lo, top, hi), new Vector3(lo, top, lo), new Vector3(hi, top, lo), new Vector3(hi, top, hi),
            Uv(lo, hi), Uv(lo, lo), Uv(hi, lo), Uv(hi, hi), color, layer);
    }

    // The gas_top strip's surface row lies on the layer's top; the rows above it (the rim and the wisps) stand over it
    private void AddSurface(in Matrix4x4 turn, float top, float band, Rgba color, ushort layer, float uShift) =>
        AddBoxSides(turn, top, top + band, 0.002f, color, layer, SurfaceRow + top * UvPerBlock, uShift);

    private void Quad(in Matrix4x4 m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc,
        Vector2 ud, Rgba color, ushort layer)
    {
        var start = (uint)_vertices.Count;
        _vertices.Add(new Vertex(Vector3.Transform(a, m), color, ua, layer));
        _vertices.Add(new Vertex(Vector3.Transform(b, m), color, ub, layer));
        _vertices.Add(new Vertex(Vector3.Transform(c, m), color, uc, layer));
        _vertices.Add(new Vertex(Vector3.Transform(d, m), color, ud, layer));
        // Both windings: the glass is seen from every side
        _indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3,
            start, start + 2, start + 1, start, start + 3, start + 2]);
    }

    // The orb each table shows: its item mesh with the world program, and its fill level as quads for the flush
    private void DrawOrbs(OrbTableManager tables, in Frustum frustum, in Matrix4x4 viewProj, Vector3 eye)
    {
        var started = false;
        var atlasBound = true;
        foreach (var (cell, state) in tables.All)
        {
            var (tier, fill) = state.Shown;
            var origin = new Vector3(cell.X, cell.Y, cell.Z);
            if (tier == 0 || !StationPasses.InView(frustum, origin)) continue;
            var filled = fill.Aspect != null && fill.Amount >= OrbItem.Capacity(tier);
            var orb = filled ? OrbItem.Filled(new ArcanaOrb(fill.Aspect!, tier)) : OrbItem.Empty(tier);
            if (InventoryOrbLedger.IdOf(orb) is not { } id) continue;
            if (!started)
            {
                _owner.WorldShader.Use();
                _owner.BindWorldTextures();
                started = true;
            }
            var mesh = _owner.Stations.BindStationMesh(id, ref atlasBound);
            if (mesh == null) continue;
            // The orb stands in its cradle turned to the viewer, so its fill always shows
            var center = origin + new Vector3(0.5f, 14.5f / 16f + OrbSize * 0.5f, 0.5f);
            var yaw = MathF.Atan2(eye.X - center.X, eye.Z - center.Z);
            var model = Matrix4x4.CreateScale(OrbSize) * Matrix4x4.CreateRotationY(yaw)
                        * Matrix4x4.CreateTranslation(center);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(center));
            mesh.Render();
            if (!filled && fill.Aspect != null && OrbFillFrames.FrameOf(fill.Amount, tier) is var frame and >= 0)
                AddFill(model, tier, fill.Aspect, frame);
        }
    }

    // The fill level over both faces of the extruded orb, a hair proud of each so it wins the depth test
    private void AddFill(in Matrix4x4 model, int tier, ArcanaAspect aspect, int frame)
    {
        var lift = tier >= 2 ? OrbFillFrames.GreaterOffsetTexels / 32f : 0f;
        var z = SpritePose.HalfThickness(1f, 32) + 0.004f;
        var layer = (ushort)(FillBase + frame);
        var color = Tint(aspect);
        Quad(model, new Vector3(-0.5f, -0.5f + lift, z), new Vector3(-0.5f, 0.5f + lift, z),
            new Vector3(0.5f, 0.5f + lift, z), new Vector3(0.5f, -0.5f + lift, z),
            new Vector2(0f, 1f), Vector2.Zero, new Vector2(1f, 0f), Vector2.One, color, layer);
        Quad(model, new Vector3(-0.5f, -0.5f + lift, -z), new Vector3(-0.5f, 0.5f + lift, -z),
            new Vector3(0.5f, 0.5f + lift, -z), new Vector3(0.5f, -0.5f + lift, -z),
            new Vector2(0f, 1f), Vector2.Zero, new Vector2(1f, 0f), Vector2.One, color, layer);
    }

    private void Flush(in Matrix4x4 viewProj, Vector3 eye)
    {
        if (_indices.Count == 0) return;
        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", eye);
        var lighting = _owner.Lighting;
        _shader.SetUniform("uFogColor", lighting.FogColor);
        _shader.SetUniform("uFogNear", lighting.FogNear);
        _shader.SetUniform("uFogFar", lighting.FogFar);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        var vertices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_vertices);
        var indices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_indices);
        if (vertices.Length > _vertexCapacity)
        {
            _vertexCapacity = vertices.Length * 2;
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_vertexCapacity * Vertex.Size), ReadOnlySpan<Vertex>.Empty,
                BufferUsageARB.DynamicDraw);
        }
        if (indices.Length > _indexCapacity)
        {
            _indexCapacity = indices.Length * 2;
            _gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(_indexCapacity * sizeof(uint)), ReadOnlySpan<uint>.Empty,
                BufferUsageARB.DynamicDraw);
        }
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, vertices);
        _gl.BufferSubData<uint>(BufferTargetARB.ElementArrayBuffer, 0, indices);
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)indices.Length, DrawElementsType.UnsignedInt, null);
        }
        _gl.BindVertexArray(0);
        _owner.Units.InvalidateTextureUnits();
    }

    public void Dispose()
    {
        _shader.Dispose();
        _gl.DeleteTexture(_texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
