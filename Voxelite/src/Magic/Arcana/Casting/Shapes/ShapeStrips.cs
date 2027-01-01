using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>
/// The effect strips that are not an aspect's: the neutral gray art the shapes, the jet and the charge orbs are drawn
/// with (<c>assets/textures/arcana/fx/shape_&lt;name&gt;.png</c>), tinted to the spell's color so that a fused heart's
/// spell takes its own. Each has a sprite byte from <see cref="First"/> on, in the order of <see cref="Names"/>, which
/// <see cref="Magic.Sprites.SpellStripSet"/> loads them by.
/// </summary>
public static class ShapeStrips
{
    /// <summary>The first sprite byte of a shape strip: far above any aspect's.</summary>
    public const byte First = 200;

    public const byte Spike = First;
    public const byte Vine = First + 1;
    public const byte Arc = First + 2;
    public const byte Lance = First + 3;
    public const byte Shard = First + 4;
    public const byte Thread = First + 5;
    public const byte Patch = First + 6;
    public const byte Ice = First + 7;
    public const byte Gust = First + 8;
    public const byte Orb = First + 9;
    public const byte Jet = First + 10;

    /// <summary>The strips' file names after <c>shape_</c>, in byte order.</summary>
    public static readonly string[] Names =
        ["spike", "vine", "arc", "lance", "shard", "thread", "patch", "ice", "gust", "orb", "jet"];

    /// <summary>What gray art is multiplied by to show <paramref name="colorSrgb"/>: the color at full brightness.</summary>
    public static Vector3 Tint(Vector3 colorSrgb)
    {
        var peak = MathF.Max(colorSrgb.X, MathF.Max(colorSrgb.Y, colorSrgb.Z));
        return peak <= 0f ? Vector3.One : colorSrgb / peak;
    }
}
