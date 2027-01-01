using System;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Content;

/// <summary>Turns an item's <c>bow</c> object into a <see cref="BowProfile"/>, refusing the item (naming its file) when a
/// field is missing or out of range. Called by <see cref="ItemLoader"/> once every content id is assigned.</summary>
internal static class BowParser
{
    /// <summary>The string's color when the item names none: a pale cord.</summary>
    internal static readonly Rgba DefaultStringColor = new(226, 218, 196);

    /// <summary>
    /// The bow profile of <paramref name="bow"/>, or null when the item has none. A bow needs a <c>bow</c> use pose to
    /// draw with, an ammo id that resolves, a positive speed and damage and a string whose tips are distinct texels inside
    /// the sprite at <paramref name="texturePath"/>, whose size the texels are measured against.
    /// </summary>
    internal static BowProfile? Parse(ItemDefinition.BowDefinition? bow, UsePose usePose, string texturePath, string path)
    {
        if (bow == null) return null;
        if (usePose != UsePose.Bow)
            throw new InvalidOperationException($"Item '{path}' has a bow but no use.pose bow to draw it with.");
        if (string.IsNullOrWhiteSpace(bow.Ammo) || !ContentFiles.TryResolve(bow.Ammo, out var ammo))
            throw new InvalidOperationException($"Item '{path}' has bow.ammo '{bow.Ammo}', which is not a registered item.");
        var speed = Positive(bow.Speed, 200f, "bow.speed", path);
        var damage = Positive(bow.Damage, 1000f, "bow.damage", path);
        var gravity = bow.Gravity ?? 1f;
        if (!(gravity >= 0f && gravity <= 2f))
            throw new InvalidOperationException($"Item '{path}' has bow.gravity {gravity}; expected 0..2.");

        var line = bow.String
            ?? throw new InvalidOperationException($"Item '{path}' has a bow without a string.");
        var (width, height) = SpriteSize(texturePath, path);
        var top = Texel(line.Top, width, height, "bow.string.top", path);
        var bottom = Texel(line.Bottom, width, height, "bow.string.bottom", path);
        if (Vector2.DistanceSquared(top, bottom) < 1e-6f)
            throw new InvalidOperationException($"Item '{path}' has a bow string whose two tips are the same texel.");
        var thickness = line.Thickness ?? 1f;
        if (!(thickness > 0f && thickness <= 4f))
            throw new InvalidOperationException($"Item '{path}' has bow.string.thickness {thickness}; expected above 0 up to 4 texels.");
        var color = DefaultStringColor;
        if (line.Color != null)
        {
            if (line.Color is not { Length: 3 } rgb || rgb.Any(c => c is < 0 or > 255))
                throw new InvalidOperationException($"Item '{path}' has a bow.string.color that is not three integers in 0..255.");
            color = new Rgba((byte)rgb[0], (byte)rgb[1], (byte)rgb[2]);
        }
        var arrows = bow.Arrows ?? 1;
        if (arrows is < 1 or > MaxArrows)
            throw new InvalidOperationException($"Item '{path}' has bow.arrows {arrows}; expected 1..{MaxArrows}.");
        var profile = new BowProfile(ammo, speed, damage, gravity, top, bottom, thickness / width, color, ParseWebs(bow.Webs, path))
        {
            AlsoShoots = ParseAlsoShoots(bow.AlsoShoots, ammo, path),
            Fork = bow.Fork ?? false,
            Arrows = arrows,
            Spread = ParseSpread(bow.Spread, arrows, path),
            Pin = ParsePin(bow.Pin, arrows, path),
            FullDraw = ParseFullDraw(bow.FullDraw, path),
            Swarm = SwarmCallParser.Parse(bow.Swarm, "bow.swarm", path),
        };
        return line.Grip == null ? profile : profile with { Grip = Texel(line.Grip, width, height, "bow.string.grip", path) };
    }

    // The most arrows one draw may shoot
    private const int MaxArrows = 5;

    // Each particle a kind of data/particles (loaded before the items), the parted air's when the bow names none and
    // nothing at all for "none"
    private static ShotLook ParseFullDraw(ItemDefinition.BowFullDrawDefinition? look, string path)
    {
        var air = ShotLook.Air;
        if (look == null) return air;
        return new ShotLook(Named(look.Streak, air.Streak), Named(look.Curl, air.Curl), Named(look.Flash, air.Flash),
            Named(look.Burst, air.Burst), Named(look.Chips, air.Chips), look.Tinted ?? false);

        string? Named(string? name, string? otherwise) => name == null
            ? otherwise
            : name == "none"
            ? null
            : SpriteParticleRegistry.TryGet(name)?.Name ?? throw new InvalidOperationException(
                $"Item '{path}' has bow.fullDraw particle '{name}', which is not one of data/particles.");
    }

    private static float ParseSpread(float? spread, int arrows, string path)
    {
        if (arrows > 1) return Positive(spread, 1f, "bow.spread", path);
        return spread == null
            ? 0f
            : throw new InvalidOperationException($"Item '{path}' has a bow.spread but shoots a single arrow.");
    }

    // The effect's name is checked with the other gear effects, once the effects are loaded (ItemLoader.ValidateGear)
    private static VolleyPin? ParsePin(ItemDefinition.BowPinDefinition? pin, int arrows, string path)
    {
        if (pin == null) return null;
        if (arrows < 2)
            throw new InvalidOperationException($"Item '{path}' has a bow.pin but shoots a single arrow.");
        if (string.IsNullOrWhiteSpace(pin.Effect))
            throw new InvalidOperationException($"Item '{path}' has a bow.pin without an effect.");
        if (pin.Seconds is not { } seconds || !(seconds >= 0.1f && seconds <= 5f))
            throw new InvalidOperationException($"Item '{path}' has bow.pin.seconds {pin.Seconds}; expected 0.1..5.");
        return new VolleyPin(pin.Effect, seconds);
    }

    // The further items a bow shoots: each a registered item, none twice and none its own ammo
    private static ushort[] ParseAlsoShoots(string[]? names, ushort ammo, string path)
    {
        if (names == null) return [];
        var ids = new ushort[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(names[i]) || !ContentFiles.TryResolve(names[i], out ids[i]))
                throw new InvalidOperationException($"Item '{path}' has bow.alsoShoots '{names[i]}', which is not a registered item.");
            if (ids[i] == ammo || Array.IndexOf(ids, ids[i], 0, i) >= 0)
                throw new InvalidOperationException($"Item '{path}' names '{names[i]}' twice among bow.ammo and bow.alsoShoots.");
        }
        return ids;
    }

    private static WebShot? ParseWebs(ItemDefinition.BowWebsDefinition? webs, string path)
    {
        if (webs == null) return null;
        var min = webs.Min ?? 1;
        var max = webs.Max ?? min;
        if (min < 1 || max < min || max > 8)
            throw new InvalidOperationException($"Item '{path}' has bow.webs {min}..{max}; expected 1..8 with min at most max.");
        var seconds = webs.Seconds ?? 4f;
        if (!(seconds >= 0.5f && seconds <= 30f))
            throw new InvalidOperationException($"Item '{path}' has bow.webs.seconds {seconds}; expected 0.5..30.");
        var radius = webs.Radius ?? 1.5f;
        if (!(radius >= 0.5f && radius <= 4f))
            throw new InvalidOperationException($"Item '{path}' has bow.webs.radius {radius}; expected 0.5..4.");
        return new WebShot(min, max, seconds, radius);
    }

    /// <summary>The sprite-local point (the unit square centered on the origin, image top at +Y, the space
    /// <c>Primitives.CreateExtrudedSprite</c> builds) of the center of texel (<paramref name="x"/>, <paramref name="y"/>)
    /// counted from the top-left of a <paramref name="width"/> by <paramref name="height"/> sprite.</summary>
    internal static Vector2 SpriteLocal(float x, float y, int width, int height) =>
        new((x + 0.5f) / width - 0.5f, 0.5f - (y + 0.5f) / height);

    /// <summary>The sprite-local point of the <c>[x, y]</c> <paramref name="texel"/> of a <paramref name="width"/> by
    /// <paramref name="height"/> sprite (<see cref="SpriteLocal"/>), refusing the item when it is not a texel inside it;
    /// <paramref name="field"/> names it in the error. Shared with <see cref="BladeParser"/>.</summary>
    internal static Vector2 Texel(float[]? texel, int width, int height, string field, string path)
    {
        if (texel is not { Length: 2 } xy || !float.IsFinite(xy[0]) || !float.IsFinite(xy[1])
            || xy[0] < 0f || xy[0] > width - 1 || xy[1] < 0f || xy[1] > height - 1)
            throw new InvalidOperationException(
                $"Item '{path}' has {field} that is not an [x, y] texel inside its {width}x{height} sprite.");
        return SpriteLocal(xy[0], xy[1], width, height);
    }

    private static float Positive(float? value, float max, string field, string path)
    {
        if (value is not { } v || !(v > 0f && v <= max))
            throw new InvalidOperationException($"Item '{path}' has {field} {value}; expected above 0 up to {max}.");
        return v;
    }

    /// <summary>The pixel size of the sprite at <paramref name="texturePath"/>, refusing the item when it is missing or
    /// not an image. Shared with <see cref="BladeParser"/>.</summary>
    internal static (int Width, int Height) SpriteSize(string texturePath, string path)
    {
        if (!File.Exists(texturePath))
            throw new InvalidOperationException($"Item '{path}' names texels of its texture '{texturePath}', which is missing.");
        using var stream = File.OpenRead(texturePath);
        var info = StbImageSharp.ImageInfo.FromStream(stream)
            ?? throw new InvalidOperationException($"Item '{path}' has a texture '{texturePath}' that is not an image.");
        return (info.Width, info.Height);
    }
}
