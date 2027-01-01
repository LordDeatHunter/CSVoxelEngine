namespace VoxelEngine.Content.Blocks;

/// <summary>
/// The sound groups of a fluid that is not water (a fluid's <c>flow.sounds</c>): a bucket scooping it
/// (<paramref name="Scoop"/>), a body falling into it (<paramref name="Enter"/>) and one coming out
/// (<paramref name="Exit"/>). Null for the bucket's own scoop, and for silence at the surface.
/// </summary>
public sealed record FluidSounds(string? Scoop, string? Enter, string? Exit);
