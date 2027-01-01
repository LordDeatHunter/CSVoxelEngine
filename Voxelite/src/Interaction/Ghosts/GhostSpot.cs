namespace VoxelEngine.Interaction.Ghosts;

/// <summary>One world cell of a shown build: the block it wants, how it stands and how it is drawn.</summary>
public readonly record struct GhostSpot((int X, int Y, int Z) Cell, ushort Wanted, GhostCell State, GhostLook Look);
