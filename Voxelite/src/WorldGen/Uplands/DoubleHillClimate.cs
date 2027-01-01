namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// The 0..1 land weights a column's stacked hills (<see cref="DoubleHills"/>) fade out by: the sea, the
/// desert, the semi-dry (arid) plains, the jungle, the highland and the wetland share.
/// </summary>
internal readonly record struct DoubleHillClimate(float Ocean, float Desert, float Arid, float Jungle,
    float Highland, float Wetland);
