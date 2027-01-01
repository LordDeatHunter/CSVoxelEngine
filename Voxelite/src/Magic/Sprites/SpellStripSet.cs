using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Arcana.Casting.Shapes;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The body and impact strips of every base aspect (<c>arcana/fx/&lt;aspect&gt;_body</c> and <c>_impact</c>) and the
/// shapes' own strips (<see cref="ShapeStrips"/>, <c>arcana/fx/shape_&lt;name&gt;</c>), read
/// from disk with their JSON and laid out as the layers of one texture array
/// (<see cref="SpriteStripLayers"/>). GL-free: <see cref="SpellSpriteRenderer"/> uploads
/// <see cref="Layers"/>. A sprite byte (<see cref="Arcana.Casting.SpellLook"/>) names an aspect's pair.
/// </summary>
public sealed class SpellStripSet : ISpriteStrips
{
    private const string Folder = "assets/textures/arcana/fx";
    private const float TexelsPerBlock = 32f;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    };

    private readonly SpriteStripLayers _layers = new();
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

    public IReadOnlyList<byte[]> Layers => _layers.All;

    public SpellStrip StripOf(in SpellSprite sprite) => sprite.Impact ? Impact(sprite.Sprite) : Body(sprite.Sprite);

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
        var first = _layers.Add(png, info.FrameSize, info.Frames, json);
        return new SpellStrip(first, info.Frames, info.SecondsPerFrame, info.Loop,
            string.Equals(info.Blend, "additive", StringComparison.OrdinalIgnoreCase),
            string.Equals(info.Blend, "glow", StringComparison.OrdinalIgnoreCase), info.FrameSize / TexelsPerBlock);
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
