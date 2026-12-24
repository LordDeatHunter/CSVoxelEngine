namespace VoxelEngine.Railway;

/// <summary>How a span looks: laid by a player, or old and rusty (the track worldgen lays, <see cref="TrackGenerator"/>).</summary>
public enum TrackLook : byte
{
    /// <summary>Fresh iron on oak sleepers.</summary>
    New = 0,

    /// <summary>Rusty rails on weathered sleepers, some missing.</summary>
    Old = 1,
}
