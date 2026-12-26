using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// What a battle tower crumbles into when it collapses (<see cref="TowerRuin"/>), by the biome it stands in, so its ruin is
/// made of the ground's own rock: sandstone and sand in the desert, frost stone and permafrost in the cold, charred stone and
/// ash in the volcanic lands, mossy stone and mud in the wet ones, plain stone elsewhere.
/// </summary>
/// <param name="Dressed">Most crumbled bricks, and the stone bricks of the dressing that stays.</param>
/// <param name="Cobble">The other crumbled bricks, the solid rubble piles and the cobblestone that stays.</param>
/// <param name="Loose">The loose rubble piles.</param>
/// <param name="Slab">The cobblestone slabs that stay (the stair's half-steps among them).</param>
/// <param name="Wall">The cobblestone walls that stay.</param>
public sealed record TowerRubble(ushort Dressed, ushort Cobble, ushort Loose, ushort Slab, ushort Wall)
{
    private static readonly TowerRubble Plain = Of("stone_bricks", "cobblestone", "gravel", "cobblestone_slab", "cobblestone_wall");
    private static readonly TowerRubble Sandstone =
        Of("sandstone", "cobbled_sandstone", "sand", "cobbled_sandstone_slab", "cobbled_sandstone_wall");
    private static readonly TowerRubble Frost =
        Of("frost_stone", "cobbled_frost_stone", "permafrost", "cobbled_frost_stone_slab", "cobbled_frost_stone_wall");
    private static readonly TowerRubble Charred =
        Of("charred_bricks", "cobbled_charred_stone", "ash", "charred_stone_slab", "charred_stone_wall");
    private static readonly TowerRubble Mossy = Plain with { Cobble = Block("mossy_cobblestone"), Loose = Block("mud") };

    /// <summary>The rubble of a tower whose center stands in <paramref name="biome"/>.</summary>
    internal static TowerRubble For(Biome biome) => biome switch
    {
        Biome.Desert => Sandstone,
        Biome.Frozen or Biome.Taiga => Frost,
        Biome.Charred => Charred,
        Biome.Jungle or Biome.Swamp or Biome.Mangrove => Mossy,
        _ => Plain
    };

    /// <summary>What a breakable block the tower was dressed with turns into where it outlasts the collapse: its plain stone
    /// becomes this rubble's, anything else (wood, chests, lanterns) stays what it is.</summary>
    internal ushort Weather(ushort block)
    {
        if (block == Plain.Dressed) return Dressed;
        if (block == Plain.Cobble) return Cobble;
        if (block == Plain.Slab) return Slab;
        return block == Plain.Wall ? Wall : block;
    }

    private static TowerRubble Of(string dressed, string cobble, string loose, string slab, string wall) =>
        new(Block(dressed), Block(cobble), Block(loose), Block(slab), Block(wall));

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
}
