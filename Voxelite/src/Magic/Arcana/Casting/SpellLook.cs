using System;
using System.Numerics;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// What a circle's spell looks like, as plain data every side can derive from the circle: its color (the heart's) and
/// its sprite, a byte that names the heart aspect's effect strips (<c>arcana/fx/&lt;aspect&gt;_body</c> and
/// <c>_impact</c>). A fused heart draws its first parent's strips, as it takes that parent's form.
/// </summary>
internal static class SpellLook
{
    /// <summary>The sprite byte for "no sprite".</summary>
    public const byte NoSprite = 0;

    /// <summary>The sRGB color of the spell <paramref name="reading"/> casts: its heart's.</summary>
    public static Vector3 ColorOf(SpellReading reading) => reading.Heart.Aspect.ColorSrgb;

    /// <summary>The sprite of the spell <paramref name="reading"/> casts.</summary>
    public static byte SpriteOf(SpellReading reading) => SpriteOf(reading.Heart.Aspect);

    /// <summary>The sprite of <paramref name="aspect"/>: one past the catalog index of the base aspect whose strips
    /// it is drawn with.</summary>
    public static byte SpriteOf(ArcanaAspect aspect) => (byte)(StripAspect(aspect).Index + 1);

    /// <summary>The base aspect <paramref name="sprite"/> names in <paramref name="catalog"/>; null for none.</summary>
    public static ArcanaAspect? AspectOf(byte sprite, ArcanaCatalog catalog) =>
        sprite != NoSprite && sprite <= catalog.Base.Count ? catalog.Base[sprite - 1] : null;

    /// <summary>
    /// What a sprite's colors are multiplied by to show a spell of <paramref name="colorSrgb"/>: nothing (white) when
    /// that is the strip aspect's own color, else the color brought to full brightness, so a fused heart's spell
    /// (magma through fire's strips) reads as its own.
    /// </summary>
    public static Vector3 TintOf(byte sprite, Vector3 colorSrgb)
    {
        if (AspectOf(sprite, ArcanaRegistry.Catalog) is not { } aspect) return Vector3.One;
        if (Vector3.DistanceSquared(aspect.ColorSrgb, colorSrgb) < 0.002f) return Vector3.One;
        var peak = MathF.Max(colorSrgb.X, MathF.Max(colorSrgb.Y, colorSrgb.Z));
        return peak <= 0f ? Vector3.One : colorSrgb / peak;
    }

    private static ArcanaAspect StripAspect(ArcanaAspect aspect) => aspect.Parents is var (first, _) ? first : aspect;
}
