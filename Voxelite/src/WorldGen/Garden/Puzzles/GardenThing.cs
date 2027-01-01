namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A thing a counting puzzle can ask the number of. Only blocks nobody can cut, move or add before the garden is conquered
/// (<c>siteLocked</c>, or a statue's <c>unbreakable</c>) may be one, so the count the garden was laid out with stays the
/// right answer.
/// </summary>
/// <param name="Icon">What the dial shows over itself.</param>
/// <param name="Blocks">The blocks that each count as one, standing on the floor's turf.</param>
/// <param name="IsSetOut">Whether the counting puzzle sets them out; false for things another puzzle brought.</param>
internal sealed record GardenThing(GardenIcon Icon, ushort[] Blocks, bool IsSetOut);
