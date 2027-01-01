using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Simulation.Arcana;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The arcana works' gas as quads, shared by the world's <see cref="ArcanaWorksPass"/> and DevStudio's alembic: an
/// alembic's layers inside its glass (the <c>arcana/fx/gas</c> strip on the sides and the top, its <c>gas_top</c> strip as
/// each layer's rolling surface, each multiplied by its aspect's color and turned by a stir's swirl), and the
/// <c>orb_fill</c> level over both faces of an orb being filled, with where that orb stands on its table. The gas glows a
/// little of its own, so it reads in a dark room. Owns the strips' array texture and adds its quads to the caller's
/// <see cref="SpriteQuadBatch"/>. Render thread only.
/// </summary>
internal sealed class ArcanaGasQuads : IDisposable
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

    /// <summary>Seconds the gas strips take to roll once.</summary>
    internal const float RollSeconds = GasFrames * SecondsPerFrame;

    private readonly GL _gl;
    private readonly SpriteQuadBatch _batch;
    private readonly bool _linearOutput;

    /// <param name="linearOutput">Whether the target is linear light (the game's scene); off, texture and color are
    /// written as displayed (DevStudio draws straight to the screen).</param>
    internal ArcanaGasQuads(GL gl, SpriteQuadBatch batch, bool linearOutput = true)
    {
        _gl = gl;
        _batch = batch;
        _linearOutput = linearOutput;
        Texture = LoadStrips(gl, linearOutput);
    }

    /// <summary>The strips' array texture, which the batch is flushed with.</summary>
    internal uint Texture { get; }

    private static uint LoadStrips(GL gl, bool srgb)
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
        return TextureLoader.UploadArray(gl, layers, Frame, Frame, srgb: srgb);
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

    /// <summary>Fills <paramref name="into"/> with the layers <paramref name="gas"/> shows: each one's aspect color in
    /// linear light and its heights in the glass (<see cref="GasLayout.Heights"/>), bottom first.</summary>
    internal static void LayersOf(GasColumn gas, List<GasLayerEase.Layer> into)
    {
        var layers = gas.Layers;
        var amounts = new int[layers.Count];
        for (var i = 0; i < amounts.Length; i++) amounts[i] = layers[i].Amount;
        var heights = GasLayout.Heights(amounts, gas.Capacity);
        into.Clear();
        for (var i = 0; i < layers.Count; i++)
            into.Add(new GasLayerEase.Layer(Linear(layers[i].Gas.Aspect), heights[i].Bottom, heights[i].Top));
    }

    /// <summary>Adds an alembic's gas, its lower cell at <paramref name="origin"/>: <paramref name="layers"/> bottom first,
    /// turned by <paramref name="angle"/> (<see cref="GasLayout.SwirlAngle"/>), the strips rolling with
    /// <paramref name="seconds"/>.</summary>
    internal void AddColumn(Vector3 origin, IReadOnlyList<GasLayerEase.Layer> layers, float angle, float seconds)
    {
        var frame = (int)(seconds / SecondsPerFrame) % GasFrames;
        var at = Matrix4x4.CreateTranslation(origin);
        // The swirl turns the gas inside its box: the sides' strip runs round, the top's turns about the middle
        var shift = angle / MathF.Tau * 4f * (GasLayout.Max - GasLayout.Min) * UvPerBlock;
        for (var i = 0; i < layers.Count; i++)
        {
            var (linear, bottom, top) = layers[i];
            var color = Tint(linear);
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

    // A linear color as a vertex carries it for this target
    private Rgba Tint(Vector3 linear)
    {
        var color = _linearOutput ? linear : ColorSpace.LinearToSrgb(linear);
        return Rgba.FromFloat(MathF.Min(1f, color.X), MathF.Min(1f, color.Y), MathF.Min(1f, color.Z), 1f);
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
            _batch.Quad(turn, a with { Y = bottom }, a with { Y = top }, b with { Y = top }, b with { Y = bottom },
                new Vector2(u0, v1), new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), color, layer);
        }
    }

    private void AddTop(in Matrix4x4 turn, float top, Rgba color, ushort layer, float angle)
    {
        float lo = GasLayout.Min, hi = GasLayout.Max;
        var spin = Matrix3x2.CreateRotation(angle, new Vector2(0.5f));
        Vector2 Uv(float x, float z) => Vector2.Transform(new Vector2(x, z), spin) * UvPerBlock;
        _batch.Quad(turn, new Vector3(lo, top, hi), new Vector3(lo, top, lo), new Vector3(hi, top, lo), new Vector3(hi, top, hi),
            Uv(lo, hi), Uv(lo, lo), Uv(hi, lo), Uv(hi, hi), color, layer);
    }

    // The gas_top strip's surface row lies on the layer's top; the rows above it (the rim and the wisps) stand over it
    private void AddSurface(in Matrix4x4 turn, float top, float band, Rgba color, ushort layer, float uShift) =>
        AddBoxSides(turn, top, top + band, 0.002f, color, layer, SurfaceRow + top * UvPerBlock, uShift);

    /// <summary>Middle of the orb standing in the cradle of the table at <paramref name="origin"/>.</summary>
    internal static Vector3 OrbCenter(Vector3 origin) => origin + new Vector3(0.5f, 14.5f / 16f + OrbSize * 0.5f, 0.5f);

    /// <summary>The orb's model matrix: in its cradle, turned to the viewer at <paramref name="eye"/> so its fill always
    /// shows.</summary>
    internal static Matrix4x4 OrbModel(Vector3 origin, Vector3 eye)
    {
        var center = OrbCenter(origin);
        return Matrix4x4.CreateScale(OrbSize) * Matrix4x4.CreateRotationY(MathF.Atan2(eye.X - center.X, eye.Z - center.Z))
               * Matrix4x4.CreateTranslation(center);
    }

    /// <summary>Adds the fill level <paramref name="amount"/> units show (none for an empty orb) over both faces of the
    /// extruded orb <paramref name="model"/> poses, a hair proud of each so it wins the depth test.</summary>
    internal void AddFill(in Matrix4x4 model, int tier, ArcanaAspect aspect, int amount)
    {
        var frame = OrbFillFrames.FrameOf(amount, tier);
        if (frame < 0) return;
        var lift = tier >= 2 ? OrbFillFrames.GreaterOffsetTexels / 32f : 0f;
        var z = SpritePose.HalfThickness(1f, 32) + 0.004f;
        var layer = (ushort)(FillBase + frame);
        var color = Tint(Linear(aspect));
        _batch.Quad(model, new Vector3(-0.5f, -0.5f + lift, z), new Vector3(-0.5f, 0.5f + lift, z),
            new Vector3(0.5f, 0.5f + lift, z), new Vector3(0.5f, -0.5f + lift, z),
            new Vector2(0f, 1f), Vector2.Zero, new Vector2(1f, 0f), Vector2.One, color, layer);
        _batch.Quad(model, new Vector3(-0.5f, -0.5f + lift, -z), new Vector3(-0.5f, 0.5f + lift, -z),
            new Vector3(0.5f, 0.5f + lift, -z), new Vector3(0.5f, -0.5f + lift, -z),
            new Vector2(0f, 1f), Vector2.Zero, new Vector2(1f, 0f), Vector2.One, color, layer);
    }

    public void Dispose() => _gl.DeleteTexture(Texture);
}
