namespace VoxelEngine.Entities.Hazards;

/// <summary>A column as a walker steps into it (<see cref="HarmProbe.Under"/>).</summary>
/// <param name="Kind">What is there.</param>
/// <param name="Level">The height of the cell its feet end up in; where it stands now for a wall or a drop.</param>
public readonly record struct Footing(FootingKind Kind, int Level);
