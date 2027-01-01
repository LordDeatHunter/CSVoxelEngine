namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// What a stretch of Dynamic sea coast is made of (<see cref="CoastShores"/>). Stored per column in
/// <see cref="ColumnData.Shore"/>; <see cref="None"/> is every column off the shore band and every
/// Legacy column, which keep the old sand shelf.
/// </summary>
public enum ShoreKind : byte
{
    None,
    /// <summary>A sand beach.</summary>
    Sand,
    /// <summary>A gravel and pebble beach.</summary>
    Gravel,
    /// <summary>Stone and cobble meeting the water.</summary>
    Rocky,
    /// <summary>A low cliff dropping straight into the sea (<see cref="CoastShores.WithCliff"/>).</summary>
    Cliff,
    /// <summary>Grass running down to the waterline over dirt.</summary>
    Grass,
    /// <summary>A muddy, marshy edge.</summary>
    Mud,
    /// <summary>Frozen soil and frost stone with ice at the waterline.</summary>
    Icy,
}
