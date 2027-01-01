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

    /// <summary>The cover of the column's biome straight on the rock, whatever the ground under it is (a cliff prow over a bare
    /// wall, a meadow or the sea, <see cref="FunkyColumns.Ground"/>); that ground keeps its own rule.</summary>
    Turf,

    /// <summary><see cref="Turf"/> over the rock layers of an arid land's bare walls (<see cref="TerrainStrata"/>).</summary>
    LayeredTurf,

    /// <summary>A giant leaning rock (<see cref="LeaningRocks.LeaningRockColumns"/>): plain rock with patches of cobble and no
    /// strata, the ground under its overhang keeping the column's own cover.</summary>
    Boulder,

    /// <summary>A dry tower or a boulder fallen off one (<see cref="DryTowers.DryTowerColumns"/>): bare through, painted in its own
    /// rock.</summary>
    DryRock,

    /// <summary>A desert hollow's bedded rock (<see cref="DesertHollows.DesertHollowStrata"/>), its lowest surface bare.</summary>
    HollowRock,

    /// <summary><see cref="HollowRock"/> with red sand on its lowest surface.</summary>
    HollowSand,

    /// <summary><see cref="HollowRock"/> with rubble on its lowest surface.</summary>
    HollowRubble,

    /// <summary><see cref="HollowRock"/> with a slab fallen from the pale cap on its lowest surface.</summary>
    HollowSlab,
}
