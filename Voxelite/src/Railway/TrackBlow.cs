namespace VoxelEngine.Railway;

/// <summary>What a blow on the track came to (<see cref="TrackMining.Hit"/>).</summary>
public enum TrackBlow : byte
{
    /// <summary>Nothing: out of reach, the span is gone, or it came faster than the tool swings.</summary>
    None,

    /// <summary>The tool in hand does not mine track (only a pickaxe does).</summary>
    Refused,

    /// <summary>It counts toward breaking the section.</summary>
    Hit,

    /// <summary>It broke the section.</summary>
    Broke,
}
