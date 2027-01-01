using System.Numerics;

namespace VoxelEngine.Particles.Crumble;

/// <summary>One piece <see cref="BlockCutter"/> cut: its box (<paramref name="Center"/> in world space, <paramref name="Half"/>
/// its half extents) and the run of the cutter's indices that draws it, whose vertices are relative to the center.</summary>
internal readonly record struct CutPiece(Vector3 Center, Vector3 Half, int FirstIndex, int IndexCount, PieceBody Body);
