namespace VoxelEngine.UI.OrbTable;

/// <summary>What a point on the orb table's screen lands on, and which of its kind.</summary>
public readonly record struct OrbTableHit(OrbTableHitKind Kind, int Index = 0);
