using System.Numerics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>One spell sprite to draw this frame: a camera-facing quad of an effect strip.</summary>
/// <param name="Position">Its center.</param>
/// <param name="Size">Its side in blocks.</param>
/// <param name="Sprite">Which aspect's strips (<see cref="Arcana.Casting.SpellLook"/>).</param>
/// <param name="Impact">The landing strip rather than the body strip.</param>
/// <param name="Age">Seconds into the strip.</param>
/// <param name="TintSrgb">What its colors are multiplied by (white: as drawn).</param>
/// <param name="Alpha">Its opacity.</param>
public readonly record struct SpellSprite(Vector3 Position, float Size, byte Sprite, bool Impact, float Age,
    Vector3 TintSrgb, float Alpha);
