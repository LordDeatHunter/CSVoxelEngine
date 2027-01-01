namespace VoxelEngine.WorldGen.Water.Grand;

/// <summary>What the land height knows of a column when a grand lake shapes it: the biome weights that keep its valley's
/// sides off (the folded or pre-island ocean, the desert, the wetland) and how much of a mountain range's own body
/// (<paramref name="Range"/>) stands there, which the lake leaves as it is.</summary>
internal readonly record struct GrandLakeClimate(float Ocean, float Desert, float Wetland, float Range);
