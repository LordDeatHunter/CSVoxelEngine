namespace VoxelEngine.WorldGen.Features;

/// <summary>One accepted wild wheat field (<see cref="WheatFields"/>): its center column and its nominal
/// radius, which the outline never passes. <see cref="None"/> (radius 0) is a cell without one.</summary>
internal sealed record WheatFieldSite(int X, int Z, float Radius)
{
    internal static readonly WheatFieldSite None = new(0, 0, 0f);
}
