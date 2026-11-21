namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>One owned volcano cell's material; none leaves the previous terrain untouched. A chest is an alcove's or
/// the arena's locked treasure chest (its state from <see cref="VolcanoShaft.ChestStateAt"/>), the heart the arena's
/// burning <c>magma_heart</c>, a slab the ramp's half-step, a wall its railing and the two waystone cells the halves of
/// the waystone room's waystone.</summary>
internal enum VolcanoCell : byte { None, Lining, Lava, Air, Magma, Chest, Heart, Slab, Wall, Waystone, WaystoneUpper }
