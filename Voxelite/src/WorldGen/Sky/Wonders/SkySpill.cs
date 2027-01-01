namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The outlet of a pond that spills over an island's rim (<see cref="FallDigger"/>), kept with its body so the stream and
/// the fall (<see cref="SkyFall"/>) are laid where the bed was dug. The stream runs along one axis, some lanes wide. Immutable.
/// </summary>
internal sealed class SkySpill
{
    /// <summary>The way out, a step along x or z, and the way across the lanes.</summary>
    internal (int X, int Z) Out { get; init; }
    internal (int X, int Z) Across => (Out.Z, Out.X);

    /// <summary>The wet columns of the stream: the row of its water, and the row the water of the column before it stood at,
    /// higher where the stream steps down.</summary>
    internal (int X, int Z, int Row, int From)[] Stream { get; init; } = [];

    /// <summary>The first column past the rim of every lane, side by side, and the row the water leaves the land in.</summary>
    internal (int X, int Z, int Row)[] Lanes { get; init; } = [];
}
