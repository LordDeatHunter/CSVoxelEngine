using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using StbImageSharp;
using VoxelEngine.Content;

namespace VoxelEngine.Particles.Sprites;

/// <summary>
/// Every <see cref="SpriteParticleKind"/>, read from <c>data/particles</c> and checked against its strip in
/// <c>textures/particles</c> when the content loads (before the items and effects that name one). GL-free: only the
/// strip's size is read here, <see cref="SpriteParticleStrips"/> reads its texels for the renderer.
/// </summary>
public static class SpriteParticleRegistry
{
    // A frame is scaled up by whole texels into the renderer's array layers (SpriteStripLayers.FrameSize)
    private static readonly int[] FrameSizes = [8, 16, 32, 64];

    private static SpriteParticleKind[] _all = [];
    private static Dictionary<string, SpriteParticleKind> _byName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every kind, by <see cref="SpriteParticleKind.Id"/>.</summary>
    public static IReadOnlyList<SpriteParticleKind> All => _all;

    /// <summary>The kind <paramref name="name"/> names (its file name, ignoring case), or null.</summary>
    public static SpriteParticleKind? TryGet(string? name) => name != null && _byName.TryGetValue(name, out var kind) ? kind : null;

    /// <summary>The kind <paramref name="name"/> names; throws when there is none.</summary>
    public static SpriteParticleKind Require(string name) =>
        TryGet(name) ?? throw new InvalidOperationException($"There is no sprite particle '{name}' in data/particles.");

    /// <summary>Loads every kind under <paramref name="assetsRoot"/>, replacing what was loaded.</summary>
    internal static void Load(string assetsRoot)
    {
        var files = ContentFiles.JsonFilesIn(Path.Combine(assetsRoot, "data", "particles"));
        if (files.Count > byte.MaxValue)
            throw new InvalidOperationException($"{files.Count} sprite particles exceed the {byte.MaxValue} a sprite byte can name.");
        var strips = Path.Combine(assetsRoot, "textures", "particles");
        var all = new SpriteParticleKind[files.Count];
        for (var i = 0; i < all.Length; i++)
        {
            var (name, path) = files[i];
            // A name both systems know would be ambiguous in a particle or flightTrail field
            if (FireParticleKinds.TryParse(name, out _))
                throw new InvalidOperationException($"Sprite particle '{path}' has the name of a fire particle kind.");
            var texture = Path.Combine(strips, name + ".png");
            var (width, height) = SizeOf(texture, path);
            all[i] = Build((byte)i, name, ContentFiles.ReadJson<SpriteParticleDefinition>(path), texture, width, height, path);
        }
        _all = all;
        _byName = all.ToDictionary(kind => kind.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The kind <paramref name="definition"/> and its <paramref name="width"/> by <paramref name="height"/>
    /// strip make, refused (naming <paramref name="path"/>) when a field is missing or out of range.</summary>
    internal static SpriteParticleKind Build(byte id, string name, SpriteParticleDefinition definition, string texture,
        int width, int height, string path)
    {
        if (Array.IndexOf(FrameSizes, height) < 0 || width < height || width % height != 0)
            throw Bad(path, $"a {width}x{height} strip; expected square frames of {string.Join(", ", FrameSizes)} texels side by side");
        var additive = definition.Blend?.ToLowerInvariant() switch
        {
            "solid" => false,
            "additive" => true,
            _ => throw Bad(path, $"blend '{definition.Blend}'; expected solid or additive"),
        };
        if (definition.Life is not [var least, var most] || !(least > 0f && most >= least && most <= 30f))
            throw Bad(path, "a life that is not [least, most] seconds, above 0 up to 30");
        if (definition.Loop != definition.SecondsPerFrame is > 0f || !definition.Loop && definition.SecondsPerFrame != null)
            throw Bad(path, $"secondsPerFrame {definition.SecondsPerFrame}; a looping strip needs one above 0 and no other has one");
        if (!(definition.Alpha > 0f && definition.Alpha <= 1f))
            throw Bad(path, $"alpha {definition.Alpha}; expected above 0 up to 1");
        if (!(definition.Trail > 0f && definition.Trail <= 1f))
            throw Bad(path, $"trail {definition.Trail}; expected above 0 up to 1");
        if (!(definition.FadeIn >= 0f && definition.FadeOut >= 0f && definition.FadeIn + definition.FadeOut <= 1f))
            throw Bad(path, "fadeIn and fadeOut that are not shares of one life");
        if (!(definition.Speed >= 0f && definition.Drag >= 0f && definition.Sway >= 0f && definition.Wind >= 0f))
            throw Bad(path, "a negative speed, drag, sway or wind");
        if (definition.Lit && additive)
            throw Bad(path, "lit set; light is never dimmed by the light around it");

        return new SpriteParticleKind
        {
            Id = id,
            Name = name,
            TexturePath = texture,
            FrameTexels = height,
            Frames = width / height,
            Additive = additive,
            LoopSecondsPerFrame = definition.SecondsPerFrame ?? 0f,
            Life = new Vector2(least, most),
            Speed = definition.Speed,
            Rise = definition.Rise,
            Gravity = definition.Gravity,
            Drag = definition.Drag,
            Sway = definition.Sway,
            Wind = definition.Wind,
            Alpha = definition.Alpha,
            FadeIn = definition.FadeIn,
            FadeOut = definition.FadeOut,
            Along = definition.Along,
            Lit = definition.Lit,
            Trail = definition.Trail,
            Tints = definition.Tints is { Length: > 0 } tints ? [.. tints.Select(tint => ParseTint(tint, path))] : [Vector3.One],
        };
    }

    private static Vector3 ParseTint(string tint, string path)
    {
        if (tint is not ['#', ..] || tint.Length != 7
            || !int.TryParse(tint.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            throw Bad(path, $"tint '{tint}'; expected #RRGGBB");
        return new Vector3((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) / 255f;
    }

    private static (int Width, int Height) SizeOf(string texture, string path)
    {
        if (!File.Exists(texture)) throw Bad(path, $"no strip '{texture}'");
        using var stream = File.OpenRead(texture);
        var info = ImageInfo.FromStream(stream) ?? throw Bad(path, $"a strip '{texture}' that is not an image");
        return (info.Width, info.Height);
    }

    private static InvalidOperationException Bad(string path, string what) => new($"Sprite particle '{path}' has {what}.");
}
