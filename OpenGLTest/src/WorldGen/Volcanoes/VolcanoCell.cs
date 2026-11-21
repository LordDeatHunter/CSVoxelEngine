namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>One owned volcano cell's material; none leaves the previous terrain untouched. A chest is an alcove's
/// locked treasure chest (its state from <see cref="VolcanoShaft.ChestState"/>).</summary>
internal enum VolcanoCell : byte { None, Lining, Lava, Air, Magma, Chest }
