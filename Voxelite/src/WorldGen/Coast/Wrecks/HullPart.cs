namespace VoxelEngine.WorldGen.Coast.Wrecks;

/// <summary>What a point of a wrecked ship is (<see cref="ShipHull.At"/>).</summary>
internal enum HullPart : byte
{
    /// <summary>Not the ship.</summary>
    Outside,

    /// <summary>The space under the deck.</summary>
    Hold,

    /// <summary>The open space over the deck, inside the rails.</summary>
    OverDeck,

    /// <summary>The hull's pale planking.</summary>
    Plank,

    /// <summary>The dark timbers: the keel, the wales and the ribs.</summary>
    Timber,

    /// <summary>The deck's planks, half a block thick.</summary>
    Deck,
}
