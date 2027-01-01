namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>What a group of dry towers makes of one chunk column's columns (<see cref="DryTowerColumns"/>), kept for the
/// paint: which stand in solid rock (a tower or a boulder), which of those in a crack, and which lie under scree.</summary>
internal sealed class DryTowerCells(DryTowerGroup group, int count)
{
    internal readonly DryTowerGroup Group = group;
    internal readonly DryTowerCell[] Cells = new DryTowerCell[count];
}

/// <summary>One column of <see cref="DryTowerCells"/>.</summary>
internal enum DryTowerCell : byte
{
    None,

    /// <summary>The land's own cover on the raised slope.</summary>
    Ground,
    Scree,
    Rock,
    Crack,
}
