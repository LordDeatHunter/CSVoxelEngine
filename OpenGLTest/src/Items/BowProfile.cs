using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Items;

/// <summary>
/// A bow's shot and string (an item's <c>bow</c>): the item it shoots and spends (<see cref="AmmoId"/>), the arrow's
/// speed and damage at a full draw (a partial draw scales both, <see cref="Interaction.BowShot"/>), how strongly gravity
/// pulls the arrow, and the string drawn between the limb tips (<see cref="StringTop"/>, <see cref="StringBottom"/>, in
/// the sprite's local unit square, the space <see cref="Player.HeldItemPose.SpriteMatrix"/> places).
/// </summary>
public sealed record BowProfile(
    ushort AmmoId,
    float Speed,
    float Damage,
    float GravityScale,
    Vector2 StringTop,
    Vector2 StringBottom,
    float StringThickness,
    Rgba StringColor);
