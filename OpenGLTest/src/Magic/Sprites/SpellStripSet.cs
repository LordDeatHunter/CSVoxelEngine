using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using StbImageSharp;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Graphics;
using VoxelEngine.Magic.Arcana.Casting.Shapes;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The body and impact strips of every base aspect (<c>arcana/fx/&lt;aspect&gt;_body</c> and <c>_impact</c>) and the
/// shapes' own strips (<see cref="ShapeStrips"/>, <c>arcana/fx/shape_&lt;name&gt;</c>), read
/// from disk with their JSON and laid out as the layers of one texture array of <see cref="FrameSize"/> texels (a
/// smaller frame is scaled up by whole texels). GL-free: <see cref="SpellSpriteRenderer"/> uploads
/// <see cref="Layers"/>. A sprite byte (<see cref="Arcana.Casting.SpellLook"/>) names an aspect's pair.
/// </summary>
public sealed class SpellStripSet
{
    /// <summary>The side of every layer, in texels: the impacts' own size.</summary>
    public const int FrameSize = 64;

    private const string Folder = "assets/textures/arcana/fx";
    private const float TexelsPerBlock = 32f;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    };

    private readonly List<byte[]> _layers = [];
    private readonly SpellStrip[] _bodies;
    private readonly SpellStrip[] _impacts;
    private readonly SpellStrip[] _shapes;

    /// <summary>Loads the strips of <paramref name="catalog"/>'s base aspects; a missing strip is left empty with a warning.</summary>
    public SpellStripSet(ArcanaCatalog catalog)
    {
        _bodies = new SpellStrip[catalog.Base.Count];
        _impacts = new SpellStrip[catalog.Base.Count];
        for (var i = 0; i < catalog.Base.Count; i++)
        {
            _bodies[i] = Load(catalog.Base[i].Id + "_body");
            _impacts[i] = Load(catalog.Base[i].Id + "_impact");
        }
        _shapes = new SpellStrip[ShapeStrips.Names.Length];
        for (var i = 0; i < _shapes.Length; i++)
            _shapes[i] = Load("shape_" + ShapeStrips.Names[i]);
    }

    /// <summary>Every frame, RGBA, <see cref="FrameSize"/> square, in array-layer order.</summary>
    public IReadOnlyList<byte[]> Layers => _layers;

    /// <summary>The flying or held body strip of <paramref name="sprite"/>; default (no frames) for none.</summary>
    public SpellStrip Body(byte sprite)
    {
        if (sprite >= ShapeStrips.First) return sprite - ShapeStrips.First < _shapes.Length ? _shapes[sprite - ShapeStrips.First] : default;
        return sprite > 0 && sprite <= _bodies.Length ? _bodies[sprite - 1] : default;
    }

    /// <summary>The landing strip of <paramref name="sprite"/>; default for none.</summary>
    public SpellStrip Impact(byte sprite) => sprite > 0 && sprite <= _impacts.Length ? _impacts[sprite - 1] : default;

    private SpellStrip Load(string name)
    {
        var png = Path.Combine(Folder, name + ".png");
        var json = Path.Combine(Folder, name + ".json");
        if (!File.Exists(png) || !File.Exists(json))
        {
            Log.Warn($"Spell strips: {name} is missing");
            return default;
        }
        var info = JsonSerializer.Deserialize<StripInfo>(File.ReadAllText(json), Json) ?? new StripInfo();
        using var stream = File.OpenRead(png);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (info.Frames <= 0 || info.FrameSize <= 0 || FrameSize % info.FrameSize != 0
            || image.Width != info.FrameSize * info.Frames || image.Height != info.FrameSize)
            throw new InvalidDataException($"{json}: {info.Frames} frames of {info.FrameSize} do not match the {image.Width}x{image.Height} strip.");

        var first = _layers.Count;
        for (var frame = 0; frame < info.Frames; frame++)
            _layers.Add(ScaleUp(TextureLoader.CropFrame(image.Data, image.Width, image.Height, info.Frames, 1, frame),
                info.FrameSize));
        return new SpellStrip(first, info.Frames, info.SecondsPerFrame, info.Loop,
            string.Equals(info.Blend, "additive", StringComparison.OrdinalIgnoreCase), info.FrameSize / TexelsPerBlock);
    }

    // A square frame of side `size` scaled to FrameSize by whole texels
    private static byte[] ScaleUp(byte[] rgba, int size)
    {
        if (size == FrameSize) return rgba;
        var factor = FrameSize / size;
        var scaled = new byte[FrameSize * FrameSize * 4];
        for (var y = 0; y < FrameSize; y++)
        for (var x = 0; x < FrameSize; x++)
            Buffer.BlockCopy(rgba, (y / factor * size + x / factor) * 4, scaled, (y * FrameSize + x) * 4, 4);
        return scaled;
    }

    private sealed class StripInfo
    {
        public int FrameSize { get; set; }
        public int Frames { get; set; }
        public float SecondsPerFrame { get; set; }
        public bool Loop { get; set; }
        public string? Blend { get; set; }
    }
}
