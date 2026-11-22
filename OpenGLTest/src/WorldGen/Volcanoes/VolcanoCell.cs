namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>One owned volcano cell's material; none leaves the previous terrain untouched. A chest is a mini-dungeon's or
/// the arena's locked treasure chest (its state from <see cref="VolcanoShaft.ChestStateAt"/>), a slab a half-step of the
/// ramp, a passage or the platform, a wall the ramp's railing and the two waystone cells the halves of the waystone
/// room's waystone.</summary>
internal enum VolcanoCell : byte { None, Lining, Lava, Air, Magma, Chest, Slab, Wall, Waystone, WaystoneUpper }
