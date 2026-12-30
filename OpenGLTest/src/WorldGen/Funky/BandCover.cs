namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// What a sealed funky column's band wears (<see cref="FunkyColumns.Cover"/>), read by the fill in place of the column's
/// own cover rule.
/// </summary>
internal enum BandCover : byte
{
    /// <summary>The column's own rule: the biome's cover, a sealed band's cover straight on stone.</summary>
    Default,

    /// <summary>Earth: grass over dirt on every exposed top of the band, whatever the biome or shore under it (a
    /// floating island, a hollow hill's roof).</summary>
    Earthen,

    /// <summary>Bare rock all through, ground cell included (a desert form, whose sand would hang in the air).</summary>
    Bare,

    /// <summary>The column's own cover on its top alone and rock under it: a craggy range's ledge over the bare floor of
    /// the hollow below it.</summary>
    CapOnly,

    /// <summary>A desert rock formation's bedded sandstone (<see cref="DesertRocks.DesertRockStrata"/>): bare through, then
    /// painted in warped red, orange and cream beds.</summary>
    Layered,

    /// <summary>A wave rock's sandstone (<see cref="DesertRocks.DesertRockStrata"/>): bare through, then painted in thin,
    /// strongly swept stripes.</summary>
    Swirled,

    /// <summary>The land's turf straight on the rock of the column's own top, whatever the ground under it is (a cliff prow
    /// over a bare wall, a meadow or a lake); that ground keeps its own rule.</summary>
    Turf,

    /// <summary>A giant leaning rock (<see cref="LeaningRocks.LeaningRockColumns"/>): plain rock with patches of cobble and no
    /// strata, the ground under its overhang keeping the column's own cover.</summary>
    Boulder,
}
