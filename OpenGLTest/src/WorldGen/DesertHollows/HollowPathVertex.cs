namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>One point of a <see cref="HollowPath"/>.</summary>
internal readonly record struct HollowPathVertex(float X, float Z, float Half, float Depth, float TopHalf);
