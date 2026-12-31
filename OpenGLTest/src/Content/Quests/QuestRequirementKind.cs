namespace VoxelEngine.Content.Quests;

/// <summary>What a <see cref="QuestRequirement"/> counts.</summary>
public enum QuestRequirementKind
{
    /// <summary>Hold a stack of an item, hot or cold when it is a metal piece, checked when an item is gained (and once
    /// when the quest unlocks).</summary>
    Obtain,

    /// <summary>Craft an item (the shapeless crafting list or the anvil), counted per result.</summary>
    Craft,

    /// <summary>Break a block with your own hands or tools.</summary>
    Break,

    /// <summary>Place a block.</summary>
    Place,

    /// <summary>Press a hand-built multiblock into its structure (a kiln, a smeltery, a bloomery), named by its anchor block.</summary>
    Build,

    /// <summary>Land the killing blow on an entity.</summary>
    Kill,

    /// <summary>Learn aspects of the new magic with the Codex Arcana: read from the player's study as how many base aspects
    /// they know, whenever one is learned (and once when the quest unlocks).</summary>
    Learn,

    /// <summary>Bind a spell circle to a staff at the spell table, counted per bind.</summary>
    Bind,

    /// <summary>Cast a spell circle for the first time: read from the player's study as how many spells they have
    /// discovered, whenever one is (and once when the quest unlocks).</summary>
    Discover,

    /// <summary>Cast a spell circle on yourself (sneak + right-click), counted per cast the authoritative side
    /// accepted.</summary>
    SelfCast,

    /// <summary>Cool a hot metal piece in water, named by its cold form, counted per piece.</summary>
    Quench,

    /// <summary>Win a wild animal's trust: any kind, or the one named, counted per animal.</summary>
    Tame,

    /// <summary>Get on a saddled mount: any kind, or the one named, counted per ride.</summary>
    Ride,

    /// <summary>Discover waystones: read from the player's discovered list, whenever one joins it (and once when the quest
    /// unlocks).</summary>
    Waystone,
}
