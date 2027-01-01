namespace VoxelEngine.WorldGen.Shapes;

/// <summary>What kind of cloud a <see cref="PuffCloud"/> is.</summary>
internal enum CloudForm : byte
{
    /// <summary>A lobed cumulus drifting free (<see cref="LobedCumulus"/>).</summary>
    Lobed,

    /// <summary>A lobed cumulus round a small island, its top cut flat under the island's land.</summary>
    Collar,

    /// <summary>A long bending chain of puffs (<see cref="CloudWorm"/>).</summary>
    Worm,
}
