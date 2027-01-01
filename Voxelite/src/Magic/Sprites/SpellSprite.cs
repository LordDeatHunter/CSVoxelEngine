using System.Numerics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// One spell sprite to draw this frame: a quad of an effect strip. By default it faces the camera; with an
/// <see cref="Axis"/> it runs along that axis and turns about it to face the camera (a spike, a lance, a stretch of
/// lightning), and with a <see cref="Side"/> as well it is fixed in the world (a patch on the ground, a pane of ice).
/// </summary>
/// <param name="Position">Its center.</param>
/// <param name="Size">Its side in blocks.</param>
/// <param name="Sprite">Which aspect's strips (<see cref="Arcana.Casting.SpellLook"/>), or a shape strip
/// (<see cref="Arcana.Casting.Shapes.ShapeStrips"/>).</param>
/// <param name="Impact">The landing strip rather than the body strip.</param>
/// <param name="Age">Seconds into the strip.</param>
/// <param name="TintSrgb">What its colors are multiplied by (white: as drawn).</param>
/// <param name="Alpha">Its opacity.</param>
public readonly record struct SpellSprite(Vector3 Position, float Size, byte Sprite, bool Impact, float Age,
    Vector3 TintSrgb, float Alpha)
{
    /// <summary>Half the quad's length as a vector from its center to the middle of its top edge (the strip's top);
    /// zero for a camera-facing quad. Across it the quad is <see cref="Size"/> wide.</summary>
    public Vector3 Axis { get; init; }

    /// <summary>Half the quad's width as a vector from its center to the middle of its right edge, for a quad fixed
    /// in the world; zero for one that turns to the camera.</summary>
    public Vector3 Side { get; init; }
}
