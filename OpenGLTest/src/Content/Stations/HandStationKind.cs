namespace VoxelEngine.Content.Stations;

/// <summary>What a one-block station turned by a hand or a shaft does (a block's <c>handStation</c>,
/// <see cref="BlockType.HandStation"/>); each kind works its own recipe folder. All of them run in
/// <see cref="Simulation.QuernManager"/>.</summary>
public enum HandStationKind : byte
{
    /// <summary>A quern: crushes one thing at a time (<c>recipes/crush</c>), by a roll a turn.</summary>
    Grind,

    /// <summary>A spinning wheel: fiber into yarn (<c>recipes/spin</c>).</summary>
    Spin,

    /// <summary>A loom: yarn into fabric (<c>recipes/weave</c>).</summary>
    Weave,
}
