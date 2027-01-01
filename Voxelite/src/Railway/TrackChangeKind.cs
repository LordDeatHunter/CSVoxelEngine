namespace VoxelEngine.Railway;

/// <summary>What a <see cref="TrackChange"/> did.</summary>
public enum TrackChangeKind : byte
{
    /// <summary>A span was laid (its two nodes with it).</summary>
    Added = 1,

    /// <summary>A span was taken out.</summary>
    Removed = 2,

    /// <summary>A switch was set.</summary>
    Switched = 3,
}
