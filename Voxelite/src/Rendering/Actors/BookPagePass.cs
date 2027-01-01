using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Book;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// What happens on the pages of every held Codex Arcana, drawn in the entity pass over the book's own mesh, in the book's
/// space (<see cref="BookPose"/>: texels, the spine at the origin): the ink sketch of the thing under study on the
/// left page, laid down texel by texel as the hold fills (<see cref="InkSketch"/>), its aspects rising from the page
/// as their icons, the page that turns from right to left once something new was written, the burst in the learned
/// aspect's color (a dot, then a plus, then a ring: no glitter), and the corner of the right page that lifts now and
/// then while the book is idle. Owns one array texture (the written page, the sketch, the burst's frames and the
/// aspect icons) and its quads (a <see cref="SpriteQuadBatch"/>). Render thread only.
/// </summary>
internal sealed class BookPagePass : IDisposable
{
    private const string PagePath = "assets/textures/arcana/book/page.png";
    private const int Layer = 64;
    private const int PageLayer = 0;
    private const int SketchLayer = 1;
    private const int BurstBase = 2;
    private const int BurstFrames = 4;
    private const int AspectBase = BurstBase + BurstFrames;
    private const int BurstTexels = 16;

    // The page block's top face, and how far over it each thing is drawn so nothing fights its depth
    private const float PageTop = 4f;
    private const float Lift = 0.06f;
    // The right page in the book's space, and the left page's picture square
    private const float PageLeft = 2f;
    private const float PageRight = 38f;
    private const float PageHigh = 24f;
    private const float PageLow = -24f;
    private const float PictureLeft = -36f;
    private const float PictureTop = 21f;
    private const float Corner = 9f;
    // A risen aspect icon's side: three of its texels to one of the page's
    private const float AspectSize = AspectIconLayout.Texels / 3f;

    private readonly GL _gl;
    private readonly RenderManager _owner;
    private readonly SpriteQuadBatch _batch;
    private readonly uint _texture;
    private readonly Dictionary<string, int> _aspectLayers = new(StringComparer.Ordinal);
    private readonly byte[] _revealed = new byte[InkSketch.Size * InkSketch.Size * 4];
    private InkSketch? _shownSketch;
    private int _shownInk = -1;

    /// <summary>The sketches drawn so far; the UI pass makes the ones wanted (<see cref="IconCapture"/>).</summary>
    internal BookSketches Sketches { get; } = new();

    internal BookPagePass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _batch = new SpriteQuadBatch(gl, owner);
        _texture = LoadLayers(gl);
    }

    private uint LoadLayers(GL gl)
    {
        var layers = new List<byte[]> { LoadInto(PagePath), new byte[Layer * Layer * 4] };
        for (var frame = 0; frame < BurstFrames; frame++) layers.Add(BurstFrame(frame));
        foreach (var aspect in ArcanaRegistry.Catalog.All)
        {
            var path = AspectIconTextures.PathOf(aspect);
            if (!File.Exists(path)) continue;
            _aspectLayers[aspect.Id] = layers.Count;
            layers.Add(LoadInto(path));
        }
        return TextureLoader.UploadArray(gl, layers, Layer, Layer, srgb: true);
    }

    // An image no larger than a layer, in the layer's top left corner
    private static byte[] LoadInto(string path)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var layer = new byte[Layer * Layer * 4];
        for (var y = 0; y < Math.Min(image.Height, Layer); y++)
            System.Buffer.BlockCopy(image.Data, y * image.Width * 4, layer, y * Layer * 4, Math.Min(image.Width, Layer) * 4);
        return layer;
    }

    // The burst's frames, white for the aspect's tint, 16 texels square in the layer's corner: a dot, a plus, a ring
    // and a wider broken ring
    private static byte[] BurstFrame(int frame)
    {
        var layer = new byte[Layer * Layer * 4];
        for (var y = 0; y < BurstTexels; y++)
        for (var x = 0; x < BurstTexels; x++)
        {
            float dx = x - 7.5f, dy = y - 7.5f;
            var distance = MathF.Sqrt(dx * dx + dy * dy);
            var on = frame switch
            {
                0 => distance < 1.5f,
                1 => (MathF.Abs(dx) < 1f && MathF.Abs(dy) < 4f) || (MathF.Abs(dy) < 1f && MathF.Abs(dx) < 4f),
                2 => distance is >= 4f and < 5.2f,
                _ => distance is >= 6.2f and < 7.3f && ((x + y) & 3) != 0,
            };
            if (!on) continue;
            var i = (y * Layer + x) * 4;
            layer[i] = layer[i + 1] = layer[i + 2] = layer[i + 3] = 255;
        }
        return layer;
    }

    /// <summary>Draws the pages of every book in <paramref name="holders"/>.</summary>
    internal void Render(Camera camera, IReadOnlyList<BookHolder> holders, float timeSeconds)
    {
        if (holders.Count == 0) return;
        _batch.Clear();
        foreach (var holder in holders)
        {
            var book = holder.Model.Book;
            var frame = book.Frame(holder.Eye, holder.YawDeg, holder.PitchDeg);
            var shade = Shade(frame.Translation);
            AddPicture(book.Page, frame, shade, timeSeconds);
            AddCorner(book, frame, shade);
            AddTurn(book, frame, shade);
            AddBurst(book, frame);
        }
        _batch.Flush(camera.GetViewProjection(), camera.RenderEye, _texture);
    }

    // How bright the unlit paper and ink are drawn there, so they sit in the book's own light
    private float Shade(Vector3 at)
    {
        var light = _owner.LightAt(at);
        return Math.Clamp(MathF.Max(light.Block, light.Sun * (0.22f + 0.78f * _owner.Lighting.Dayness)), 0.2f, 1f);
    }

    private static Rgba Gray(float shade) => Rgba.FromFloat(shade, shade, shade, 1f);

    private void AddPicture(BookPage page, in Matrix4x4 frame, float shade, float time)
    {
        if (page.Target is not { } target) return;
        var z = PageTop + Lift;
        if (Sketches.Get(target) is { } sketch)
        {
            Upload(sketch, page.Ink);
            const float side = InkSketch.Size;
            const float uv = side / Layer;
            _batch.Quad(frame, new Vector3(PictureLeft, PictureTop - side, z), new Vector3(PictureLeft, PictureTop, z),
                new Vector3(PictureLeft + side, PictureTop, z), new Vector3(PictureLeft + side, PictureTop - side, z),
                new Vector2(0f, uv), Vector2.Zero, new Vector2(uv, 0f), new Vector2(uv, uv), Gray(shade), SketchLayer);
        }
        var rise = page.Rise;
        if (rise <= 0f) return;
        var aspects = page.Aspects;
        var eased = MathUtils.SmoothStep(rise);
        for (var i = 0; i < aspects.Count; i++)
        {
            if (!_aspectLayers.TryGetValue(aspects[i].Aspect.Id, out var layer)) continue;
            // Each icon leaves the foot of the picture and comes to rest over the lines under it, drifting a little
            var size = MathUtils.Lerp(4f, AspectSize, eased);
            var x = PictureLeft + 16f + (i - (aspects.Count - 1) * 0.5f) * 11f;
            var y = MathUtils.Lerp(-12f, -17f, eased) + MathF.Sin(time * 2.1f + i * 1.7f) * 0.5f * eased;
            var height = z + MathUtils.Lerp(0.2f, 6f, eased);
            const float uv = (float)AspectIconLayout.Texels / Layer;
            _batch.Quad(frame, new Vector3(x - size * 0.5f, y - size * 0.5f, height), new Vector3(x - size * 0.5f, y + size * 0.5f, height),
                new Vector3(x + size * 0.5f, y + size * 0.5f, height), new Vector3(x + size * 0.5f, y - size * 0.5f, height),
                new Vector2(0f, uv), Vector2.Zero, new Vector2(uv, 0f), new Vector2(uv, uv), Rgba.White, (ushort)layer);
        }
    }

    // The sketch layer holds one picture at one share of its ink; it is written again only when either moved
    private void Upload(InkSketch sketch, float ink)
    {
        var step = (int)MathF.Round(MathUtils.Clamp01(ink) * 64f);
        if (ReferenceEquals(_shownSketch, sketch) && _shownInk == step) return;
        _shownSketch = sketch;
        _shownInk = step;
        sketch.Reveal(step / 64f, _revealed);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.TexSubImage3D<byte>(TextureTarget.Texture2DArray, 0, 0, 0, SketchLayer, InkSketch.Size, InkSketch.Size, 1,
            PixelFormat.Rgba, PixelType.UnsignedByte, _revealed);
        _owner.Units.InvalidateTextureUnits();
    }

    // The right page's lower outer corner curls up off the page, a shadow left where it lay
    private void AddCorner(BookPose book, in Matrix4x4 frame, float shade)
    {
        var lift = book.CornerLift;
        if (lift <= 0.01f) return;
        var z = PageTop + Lift;
        var a = new Vector3(PageRight - Corner, PageLow, z);
        var b = new Vector3(PageRight, PageLow + Corner, z);
        var corner = new Vector3(PageRight, PageLow, z);
        var lifted = new Vector3(PageRight - lift * 0.9f, PageLow + lift * 0.9f, z + lift);
        _batch.Quad(frame, a, b, corner, corner, PageUv(a), PageUv(b), PageUv(corner), PageUv(corner), Gray(shade * 0.62f), PageLayer);
        _batch.Quad(frame, a, b, lifted, lifted, PageUv(a), PageUv(b), PageUv(corner), PageUv(corner), Gray(shade), PageLayer);
    }

    // A written page swings over the spine from the right page onto the left, its outer half trailing
    private void AddTurn(BookPose book, in Matrix4x4 frame, float shade)
    {
        var turn = book.Turn;
        if (turn < 0f) return;
        var angle = MathUtils.SmoothStep(turn) * MathF.PI;
        var lag = MathF.Sin(angle) * 0.45f;
        var middle = (PageLeft + PageRight) * 0.5f;
        var inner = Swung(PageLeft, angle, 0f);
        var bend = Swung(middle, angle, 0f);
        var outer = bend + (Swung(PageRight, angle - lag, 0f) - Swung(middle, angle - lag, 0f));
        AddStrip(frame, inner, bend, PageLeft, middle, shade);
        AddStrip(frame, bend, outer, middle, PageRight, shade * 0.94f);
    }

    // A point of the turning page at distance x from the spine, swung by angle (0 flat on the right, pi on the left)
    private static Vector3 Swung(float x, float angle, float y) =>
        new(x * MathF.Cos(angle), y, PageTop + Lift * 3f + x * MathF.Sin(angle));

    private void AddStrip(in Matrix4x4 frame, Vector3 near, Vector3 far, float nearX, float farX, float shade)
    {
        _batch.Quad(frame, near with { Y = PageLow }, near with { Y = PageHigh }, far with { Y = PageHigh }, far with { Y = PageLow },
            PageUv(new Vector3(nearX, PageLow, 0f)), PageUv(new Vector3(nearX, PageHigh, 0f)),
            PageUv(new Vector3(farX, PageHigh, 0f)), PageUv(new Vector3(farX, PageLow, 0f)), Gray(shade), PageLayer);
    }

    // The written page's texel for a point of the right page
    private static Vector2 PageUv(Vector3 point) => new((point.X - PageLeft) / Layer, (PageHigh - point.Y) / Layer);

    private void AddBurst(BookPose book, in Matrix4x4 frame)
    {
        var burst = book.Burst;
        if (burst < 0f) return;
        var index = Math.Min(BurstFrames - 1, (int)(burst * BurstFrames));
        var linear = ColorSpace.SrgbToLinear(book.BurstColor);
        var color = Rgba.FromFloat(MathF.Min(1f, linear.X), MathF.Min(1f, linear.Y), MathF.Min(1f, linear.Z), 1f);
        var center = new Vector3(PictureLeft + 16f, PictureTop - 16f, PageTop + Lift * 2f + burst * 5f);
        var half = MathUtils.Lerp(8f, 14f, burst);
        const float uv = (float)BurstTexels / Layer;
        _batch.Quad(frame, center + new Vector3(-half, -half, 0f), center + new Vector3(-half, half, 0f),
            center + new Vector3(half, half, 0f), center + new Vector3(half, -half, 0f),
            new Vector2(0f, uv), Vector2.Zero, new Vector2(uv, 0f), new Vector2(uv, uv), color, (ushort)(BurstBase + index));
    }

    public void Dispose()
    {
        _batch.Dispose();
        _gl.DeleteTexture(_texture);
    }
}
