namespace VoxelEngine.Content.Models;

/// <summary>
/// The 3D shape an item is drawn as while it flies as a projectile, and nowhere else (its JSON <c>throwModel</c>): the
/// icon, the drop and the copy in a hand stay the sprite. <paramref name="Shape"/> is authored like a
/// <see cref="HeldModel"/> (tip toward +Y, 16 units to the sprite's side) and takes the flying sprite's place at the
/// sprite's size; <paramref name="Flight"/> is how it turns in the air.
/// </summary>
public sealed record ThrowModel(HeldModel Shape, ThrowFlight Flight);
