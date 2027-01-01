namespace VoxelEngine.UI.OrbTable;

/// <summary>What a point on the orb table's screen lands on (<see cref="OrbTableLayout.HitAt"/>).</summary>
public enum OrbTableHitKind : byte
{
    /// <summary>Outside the table.</summary>
    None,

    /// <summary>On the table, on nothing that reacts.</summary>
    Table,

    Close,

    /// <summary>A gas of the tray (<see cref="OrbTableHit.Index"/> into <see cref="OrbTableView.Picks"/>).</summary>
    Pick,

    /// <summary>The button that sets the table to no gas.</summary>
    Clear,

    /// <summary>The INFUSE button.</summary>
    Infuse,

    /// <summary>The orb in the cradle, partly filled.</summary>
    Cradle,

    /// <summary>The table's empty orbs.</summary>
    Empties,

    /// <summary>Filled orbs waiting for the item pipe (an index into <see cref="OrbTableView.Filled"/>).</summary>
    Filled,

    /// <summary>Orbs the player carries (an index into <see cref="OrbTableView.Carried"/>).</summary>
    Carried,
}
