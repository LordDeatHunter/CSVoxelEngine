namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>The designs of the platforms hanging under the islands (<see cref="HangingPlatforms"/>). Each has its measure in
/// <see cref="HangingMeasure"/> and its builder in <see cref="HangingPlatforms"/>.</summary>
internal enum HangingStyle
{
    /// <summary>A railed deck of windcedar planks on ropes.</summary>
    PlankDeck,

    /// <summary>A terrace of tiles and bricks with a low wall and flower beds, on chains.</summary>
    Terrace,

    /// <summary>A deck with an open tea pavilion under a slate roof.</summary>
    TeaPavilion,

    /// <summary>A deck with a one-room hut under a slate roof.</summary>
    Hut,

    /// <summary>Small decks at different heights, joined by a stair and a rope.</summary>
    Tiers,

    /// <summary>A round skystone dais with a fire in its middle, on chains.</summary>
    Dais,

    /// <summary>A long stage with a crane, a load on its rope and stacked goods.</summary>
    Mooring,

    /// <summary>A deck hanging crooked by what ropes are left, boards missing.</summary>
    Broken,

    /// <summary>A basket of three blocks by three to five: what fits where nothing else does.</summary>
    Lookout,

    /// <summary>The wide terrace with a waystone in its shrine (<see cref="Terrace.TerraceDeck"/>): a feature of its own, never tried
    /// with the others.</summary>
    WaystoneTerrace,
}
