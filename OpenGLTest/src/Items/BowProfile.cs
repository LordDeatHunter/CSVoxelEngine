using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Items;

/// <summary>
/// A bow's shot and string (an item's <c>bow</c>): the item it shoots and spends (<see cref="AmmoId"/>), the arrow's
/// speed and damage at a full draw (a partial draw scales both, <see cref="Interaction.BowShot"/>), how strongly gravity
/// pulls the arrow, and the string drawn between the limb tips (<see cref="StringTop"/>, <see cref="StringBottom"/>, in
/// the sprite's local unit square, the space <see cref="Player.HeldItemPose.SpriteMatrix"/> places). A webshot bow's arrows
/// also string temporary webs where they strike (<see cref="Webs"/>).
/// </summary>
public sealed record BowProfile(
    ushort AmmoId,
    float Speed,
    float Damage,
    float GravityScale,
    Vector2 StringTop,
    Vector2 StringBottom,
    float StringThickness,
    Rgba StringColor,
    WebShot? Webs = null)
{
    // The grip's default depth off the string, as a share of the chord
    private const float DefaultBraceShare = 0.33f;

    /// <summary>The bow's grip in the sprite's local unit square: the middle of its limbs, which the bow hand holds
    /// and the bow bends about. Unless the item names one it is taken off the middle of the string, to the side the
    /// limbs bow toward (the left of the chord from the bottom tip to the top one).</summary>
    public Vector2 Grip
    {
        get
        {
            if (_grip is { } grip) return grip;
            var chord = StringTop - StringBottom;
            return (StringTop + StringBottom) * 0.5f + new Vector2(-chord.Y, chord.X) * DefaultBraceShare;
        }
        init => _grip = value;
    }

    private readonly Vector2? _grip;
}

/// <summary>The temporary webs a webshot bow's arrow strings where it strikes (<see cref="Simulation.Dens.TempWebs"/>):
/// <see cref="Min"/>..<see cref="Max"/> webs in the open cells within <see cref="Radius"/> blocks of the hit, each lasting
/// <see cref="Seconds"/>.</summary>
public sealed record WebShot(int Min, int Max, float Seconds, float Radius);
