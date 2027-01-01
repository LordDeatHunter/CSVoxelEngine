namespace VoxelEngine.WorldGen.Passages;

/// <summary>One column of a passage: its part, what it wears, the row of its ground, the highest open row under a roof, how
/// far in it lies from the nearer mouth (negative outside) and the upright column of broken rock it belongs to.</summary>
internal readonly record struct PassageCell(PassagePart Part, PassageCover Cover, int Floor, int Top, float Inside, ulong Rock);
