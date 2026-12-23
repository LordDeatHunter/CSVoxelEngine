using System.Numerics;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// One tile of the breaking loading picture at a moment (<see cref="LoadingMosaic.Piece"/>): where it has moved to
/// from its place, how it is turned and how much of it is left.
/// </summary>
/// <param name="Offset">Canvas units the tile's middle has moved from its place.</param>
/// <param name="Scale">Its size, from 1 (whole) down to 0 (gone).</param>
/// <param name="Spin">Radians it has turned in the picture's plane.</param>
/// <param name="Tumble">Radians it has turned out of the picture's plane, about <paramref name="Axis"/>.</param>
/// <param name="Axis">Direction of the tumble's axis in the picture's plane, radians.</param>
/// <param name="Seam">How bright its seams glow, 0..1.</param>
/// <param name="Edge">How strongly its edges are lit as a loose tile's, 0..1.</param>
public readonly record struct MosaicPiece(Vector2 Offset, float Scale, float Spin, float Tumble, float Axis, float Seam, float Edge)
{
    /// <summary>The tile sits untouched in the picture: nothing shows that it is a tile.</summary>
    public bool IsInPlace => Offset == Vector2.Zero && Scale >= 1f && Spin == 0f && Tumble == 0f && Seam <= 0f && Edge <= 0f;

    /// <summary>Nothing of the tile is left to draw.</summary>
    public bool IsGone => Scale <= 0f;
}
