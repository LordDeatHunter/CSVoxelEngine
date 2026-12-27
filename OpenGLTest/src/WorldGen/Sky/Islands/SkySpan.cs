namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// One run of an island's cells in a column, inclusive world rows: its lowest cell, its highest, and the highest water
/// cell standing on it (<see cref="Top"/> itself where it is dry).
/// </summary>
public readonly record struct SkySpan(short Bottom, short Top, short Water)
{
    /// <summary>A dry span.</summary>
    public SkySpan(int bottom, int top) : this((short)bottom, (short)top, (short)top)
    {
    }
}
