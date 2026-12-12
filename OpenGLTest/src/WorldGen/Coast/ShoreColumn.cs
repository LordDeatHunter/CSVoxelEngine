namespace VoxelEngine.WorldGen.Coast;

/// <summary>A shore column's kind and the land biome its coast belongs to (<see cref="CoastShores"/>), the
/// two inputs the column fill needs, so it never samples the climate again.</summary>
public readonly record struct ShoreColumn(ShoreKind Kind, Biome Land);
