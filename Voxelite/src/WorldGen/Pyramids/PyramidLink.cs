namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>One join of a pyramid layout: rooms <paramref name="A"/> and <paramref name="B"/> (indices into
/// <see cref="PyramidLayout.Rooms"/>; for a stair, A is the lower room) and how they are joined.</summary>
public readonly record struct PyramidLink(int A, int B, PyramidLinkKind Kind);
