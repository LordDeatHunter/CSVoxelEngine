namespace VoxelEngine.UI.Menus;

/// <summary>
/// One tile of the loading picture at a moment of the reveal (<see cref="MosaicPattern.Piece"/>). A tile never leaves
/// its place: it shrinks to its center.
/// </summary>
/// <param name="Scale">Its size, from 1 (whole) down to 0 (gone).</param>
/// <param name="Flash">How strongly it is brightened, 0..1: a short flash as it starts to go.</param>
public readonly record struct MosaicPiece(float Scale, float Flash)
{
    /// <summary>The tile sits untouched in the picture: nothing shows that it is a tile.</summary>
    public bool IsInPlace => Scale >= 1f && Flash <= 0f;

    /// <summary>Nothing of the tile is left to draw.</summary>
    public bool IsGone => Scale <= 0f;
}
