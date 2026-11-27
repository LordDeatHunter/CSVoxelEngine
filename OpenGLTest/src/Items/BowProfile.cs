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
    WebShot? Webs = null);

/// <summary>The temporary webs a webshot bow's arrow strings where it strikes (<see cref="Simulation.Dens.TempWebs"/>):
/// <see cref="Min"/>..<see cref="Max"/> webs in the open cells within <see cref="Radius"/> blocks of the hit, each lasting
/// <see cref="Seconds"/>.</summary>
public sealed record WebShot(int Min, int Max, float Seconds, float Radius);
