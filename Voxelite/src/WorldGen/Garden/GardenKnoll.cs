namespace VoxelEngine.WorldGen.Garden;

/// <summary>A swell on a garden's hill: its middle in the garden's frame, its radius and the rows it adds there.</summary>
internal readonly record struct GardenKnoll(float U, float V, float Radius, float Rows);
