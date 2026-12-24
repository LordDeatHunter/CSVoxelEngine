using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// The body shapes by value: every <see cref="ISpellBodyShape"/> class in the game assembly
/// (<see cref="CastDiscovery{T}"/>). A value with no class, and <see cref="SpellBodyShape.Sprite"/>, draws one sprite of
/// the body's strip, its radius across.
/// </summary>
internal static class SpellBodyShapes
{
    private static readonly ISpellBodyShape?[] ByValue = Build();

    /// <summary>Whether <paramref name="shape"/> has a class of its own.</summary>
    public static bool Has(SpellBodyShape shape) => ByValue[(byte)shape] != null;

    /// <summary>Whether a body of <paramref name="shape"/> stays put between snapshots (<see cref="ISpellBodyShape.Anchored"/>).</summary>
    public static bool Anchored(SpellBodyShape shape) => ByValue[(byte)shape]?.Anchored ?? false;

    /// <summary>Whether a body of <paramref name="shape"/> sheds a spark trail; a plain sprite does.</summary>
    public static bool Trails(SpellBodyShape shape) => ByValue[(byte)shape]?.Trails ?? true;

    /// <summary>Adds the sprites <paramref name="body"/> is drawn with.</summary>
    public static void Draw(in SpellBodyView body, float now, List<SpellSprite> into)
    {
        if (ByValue[(byte)body.Shape] is { } shape)
        {
            shape.Draw(body, now, into);
            return;
        }
        into.Add(new SpellSprite(body.Position, body.Radius * 2f, body.Sprite, false, now,
            SpellLook.TintOf(body.Sprite, body.ColorSrgb), 1f));
    }

    private static ISpellBodyShape?[] Build()
    {
        var shapes = new ISpellBodyShape?[256];
        foreach (var shape in CastDiscovery<ISpellBodyShape>.Instances)
        {
            if (shapes[(byte)shape.Shape] is { } taken)
                throw new InvalidOperationException(
                    $"Two body shapes claim '{shape.Shape}': {taken.GetType().Name} and {shape.GetType().Name}.");
            shapes[(byte)shape.Shape] = shape;
        }
        return shapes;
    }
}
