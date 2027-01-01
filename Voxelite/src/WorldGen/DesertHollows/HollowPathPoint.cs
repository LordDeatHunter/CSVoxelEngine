namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>Where a column lies beside a <see cref="HollowPath"/>: how far off its line (negative on its left), how far along
/// it, and the path's half width, floor depth under the datum and half width at the top there.</summary>
internal readonly record struct HollowPathPoint(float Side, float Along, float Half, float Depth, float TopHalf);
