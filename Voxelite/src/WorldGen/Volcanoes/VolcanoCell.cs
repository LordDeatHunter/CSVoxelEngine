namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>One owned volcano cell's material; none leaves the previous terrain untouched. Lining is the raw charred
/// rock, brick, paving, basalt and obsidian the dungeon's masonry, a chest a hall's or the arena's locked treasure chest
/// (its state from <see cref="VolcanoShaft.ChestStateAt"/>), a slab a half-step of a stair or the platform, a wall a
/// railing, a lantern one hanging from a ceiling and the two waystone cells the halves of a waystone.</summary>
internal enum VolcanoCell : byte
{
    None, Lining, Lava, Air, Magma, Chest, Slab, Wall, Waystone, WaystoneUpper, Brick, Paving, Basalt, Obsidian, Lantern, Ember, Chain, Cracked, Brazier
}
