namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// The 0..1 shares of a column's three stacked-hill tiers (<see cref="DoubleHills.Tiers"/>): the broad base
/// swell, the back hill riding on high ground and the hump riding on the back hill.
/// </summary>
internal readonly record struct DoubleHillTiers(float Base, float Back, float Hump);
