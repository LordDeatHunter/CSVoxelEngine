namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// One accepted coastal feature (<see cref="CoastFeatures"/>): its center column, its kind, the land
/// biome whose rock and cover it wears, and the hash its every dimension is drawn from.
/// </summary>
internal readonly record struct CoastFeatureSite(int X, int Z, CoastFeatureKind Kind, Biome Land, ulong Hash);
