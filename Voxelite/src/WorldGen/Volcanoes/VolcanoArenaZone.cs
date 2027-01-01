namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>What a column of a volcano's boss arena is (<see cref="VolcanoArena.ZoneAt"/>): open lava, a part of the
/// hanging deck that never breaks (<see cref="Core"/>, <see cref="Span"/>), a part of it an attack may break
/// (<see cref="Ring"/>, <see cref="Wing"/>, <see cref="Rib"/>: the cells of one <see cref="VolcanoArena.PieceAt"/> piece), or the
/// chamber's own rock round the lake (<see cref="Shore"/>, <see cref="Ramp"/>, <see cref="Gallery"/>).</summary>
internal enum VolcanoArenaZone : byte
{
    /// <summary>Open lava with nothing over it: the well in the deck's middle or the lake round the deck.</summary>
    Lava,

    /// <summary>The unbreakable ring of deck round the well.</summary>
    Core,

    /// <summary>The unbreakable middle of one of the four walks from the core out to the gallery; the first runs to
    /// the gate, the third to the chest.</summary>
    Span,

    /// <summary>A breakable eighth of the outer ring round the core.</summary>
    Ring,

    /// <summary>A breakable wing along one side of a span, over the lake.</summary>
    Wing,

    /// <summary>A half slab sticking out over the lake from the edge of a ring eighth or a wing (<see cref="VolcanoRib"/>),
    /// part of that piece.</summary>
    Rib,

    /// <summary>The low rock shore at the lava's own level, all round the lake: the way out of the lava.</summary>
    Shore,

    /// <summary>A stair of half steps from the shore up to the gallery, either side of every span.</summary>
    Ramp,

    /// <summary>The rock gallery at the deck's height, from over the shore out to the chamber's wall.</summary>
    Gallery
}
