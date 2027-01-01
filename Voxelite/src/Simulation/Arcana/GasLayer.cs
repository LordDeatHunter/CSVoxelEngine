using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>One layer of gas lying in an alembic's glass: an aspect at a tier and how many units of it.</summary>
/// <param name="Gas">The aspect and tier.</param>
/// <param name="Amount">Units, 1 or more.</param>
public readonly record struct GasLayer(ArcanaOrb Gas, int Amount);
