namespace VoxelEngine.WorldGen.Chambers;

/// <summary>The landform family a chamber is furnished from; a big chamber takes two or three.</summary>
internal enum ChamberTheme : byte
{
    /// <summary>Waisted pillars in a row, a ring or a loose group, round, fluted or leaning.</summary>
    PillarHall,
    /// <summary>Pillars snapped into a stump below and a tooth above.</summary>
    BrokenPillars,
    /// <summary>Freestanding natural arches on the floor (the surface's arch rib).</summary>
    NaturalArches,
    /// <summary>A rock bridge across the room, buttressed into the walls.</summary>
    RockBridge,
    /// <summary>Table rocks: broad caps on narrow necks.</summary>
    TableRocks,
    /// <summary>Hills with a second hill on their slope.</summary>
    DoubleHills,
    /// <summary>A field of spires rising from the floor and teeth hanging from the roof.</summary>
    SpireField,
    /// <summary>The floor rises toward one wall in stepped shelves.</summary>
    Terraces,
    /// <summary>Folded rock curtains hanging from the roof.</summary>
    Curtains,
    /// <summary>A hole in the floor dropping to a lower room.</summary>
    Sinkhole,
    /// <summary>A slab that seems to float, held up by one thin leg.</summary>
    HeldSlab,
    /// <summary>A ledge running round the wall.</summary>
    RingLedge,
    /// <summary>Bedded rock stacks (the surface's layered rock).</summary>
    RockStacks,
}
