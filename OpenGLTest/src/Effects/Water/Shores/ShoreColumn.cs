namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// One column of the shore field: how far its middle is from the edge (<paramref name="Distance"/>, above 0 on the fluid, under
/// 0 on land), how strong the waves are there (<paramref name="Strength"/>, 0..1, 0 for none), whether they spill onto the land
/// there (<paramref name="Spill"/>), and the row and number (<see cref="ShoreFluids"/>) of the surface they run on.
/// <paramref name="Washed"/>: land a wave can lie on.
/// </summary>
public readonly record struct ShoreColumn(float Distance, float Strength, float Spill, int Level, byte Fluid, bool Washed)
{
    /// <summary>A column with no shore near it.</summary>
    public static readonly ShoreColumn None = new(-ShoreSolver.LandReach, 0f, 0f, 0, 0, false);
}
