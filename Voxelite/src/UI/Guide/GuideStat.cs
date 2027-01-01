namespace VoxelEngine.UI.Guide;

/// <summary>One of a piece of equipment's numbers on its page: what it is, how it reads, and how it compares with the best
/// the player knows of its kind (0..1, 1 being the best itself).</summary>
public readonly record struct GuideStat(string Label, string Value, float Share);
