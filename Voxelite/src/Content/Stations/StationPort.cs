namespace VoxelEngine.Content.Stations;

/// <summary>
/// One slot of a station a pipe can work (plans/TODO.md P-20): what goes in through it (fuel, a melt charge, an ore, a
/// food, a hide) or comes out of it (a baked brick, a steel bloom, a bloom, a cooked food, a cast, a forged part).
/// <see cref="StationPortCatalog"/> lists each station's; <c>Simulation.Logistics.StationPorts</c> works them.
/// </summary>
public enum StationPort : byte
{
    /// <summary>A kiln's or a bloomery's hearth (in).</summary>
    Fuel,

    /// <summary>A kiln's vessel: a charge of something that melts (in).</summary>
    Melt,

    /// <summary>A kiln's bake chamber (in).</summary>
    Bake,

    /// <summary>What a kiln's bake chamber finished (out).</summary>
    Baked,

    /// <summary>A smeltery's carburizer: an iron bloom or its fuel (in).</summary>
    Carburize,

    /// <summary>The steel blooms a smeltery's carburizer finished (out).</summary>
    Steel,

    /// <summary>A bloomery's ore (in).</summary>
    Ore,

    /// <summary>The blooms a bloomery finished (out).</summary>
    Bloom,

    /// <summary>A campfire's grill (in).</summary>
    Food,

    /// <summary>What a campfire cooked (out).</summary>
    Cooked,

    /// <summary>A quern's crushable (in; what it grinds comes out of its <see cref="Product"/>).</summary>
    Grind,

    /// <summary>What a barrel soaks into something else (in).</summary>
    Hides,

    /// <summary>What turns a barrel's water into another liquid (in).</summary>
    Bark,

    /// <summary>What a barrel tanned (out).</summary>
    Tanned,

    /// <summary>A finished cast in a mold or basin (out).</summary>
    Cast,

    /// <summary>A work station's stack (in; what its hits make comes out of its <see cref="Product"/>, unless it waits
    /// for the hand that collects it).</summary>
    Stack,

    /// <summary>What a quern, a spinning wheel, a loom, a work station or a stump throws out the moment it is made (out): nothing waits there, it is
    /// handed to the pipes against the station as it comes (<c>StationOutput</c>), a pulling side's first.</summary>
    Product,

    /// <summary>An alembic's cauldron (in): things that carry aspects, to smelt into gas.</summary>
    Smelt,

    /// <summary>An orb table's empty orbs (in).</summary>
    Orbs,

    /// <summary>An orb table's tray of filled orbs (out).</summary>
    Filled,

    /// <summary>A work station's second input, stacked beside its stack (in; a chain piece's lining or plates, see
    /// <c>WorkRecipe.ExtraId</c>): what arrives here never starts the stack itself.</summary>
    Extra,

    /// <summary>The cold metal a smeltery's or a bloomery's fire heats (in; a kiln heats it in its bake chamber).</summary>
    Heat,

    /// <summary>The hot metal waiting there (out).</summary>
    Heated,

    /// <summary>A coke oven's chamber (in).</summary>
    Char,

    /// <summary>What a coke oven's batch left (out); its liquid leaves by a fluid pipe.</summary>
    Charred,

    /// <summary>A spinning wheel's fiber or a loom's yarn (in; what it makes comes out of its <see cref="Product"/>).</summary>
    Fiber,
}
