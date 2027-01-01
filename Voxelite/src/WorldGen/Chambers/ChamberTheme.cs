namespace VoxelEngine.WorldGen.Chambers;

/// <summary>The landform family a chamber is furnished from; a big chamber mixes up to four.</summary>
internal enum ChamberTheme : byte
{
    /// <summary>Waisted pillars flaring into floor and roof, in rows, rings or groups; round, fluted, twisted, leaning or twin.</summary>
    PillarHall,
    /// <summary>A hall of pillars most of which have snapped into a ragged stump and tooth, rubble at their feet.</summary>
    BrokenPillars,
    /// <summary>Natural arches on the floor (the surface's arch rib): freestanding, in step, or buttressing the wall.</summary>
    NaturalArches,
    /// <summary>A rock bridge from wall to wall, high over the floor or low across a sinkhole.</summary>
    RockBridge,
    /// <summary>Table rocks: broad mesas, capped hoodoos, or slabs tilted on one thin leg.</summary>
    TableRocks,
    /// <summary>Hills with a second hill on their slope.</summary>
    DoubleHills,
    /// <summary>Clusters of great stalagmites and stalactites of every height, some pairs about to meet.</summary>
    SpireField,
    /// <summary>Rimstone terraces climbing toward the wall, their rims damming shallow pools.</summary>
    Terraces,
    /// <summary>Sets of folded rock curtains hanging from the roof, frayed into drips.</summary>
    Curtains,
    /// <summary>A drop through the floor to a lower room: a round shaft or a rift.</summary>
    Sinkhole,
    /// <summary>Shelves growing out of the wall at different heights, narrowing back into it.</summary>
    WallShelves,
    /// <summary>Bedded rock stacks (the surface's layered rock): buttes, hoodoos or top-heavy stacks.</summary>
    RockStacks,
    /// <summary>Clusters of hexagonal basalt columns stepping up to a peak, standing or hanging.</summary>
    OrganPipes,
    /// <summary>Breakdown: heaps of slabs fallen from the roof, leaning on each other.</summary>
    Breakdown,
    /// <summary>Rocks hanging from the roof on a neck (the surface's floating island, hung).</summary>
    Pendants,
    /// <summary>Druses of hexagonal rock shards splaying from one root, crisp as crystal.</summary>
    Shards,
}
