namespace VoxelEngine.UI.Look;

/// <summary>
/// One nine-slice piece of a look's sprite sheet, in the sheet's pixels (an art pixel, <see cref="Bevel.PixelSize"/>
/// canvas units): the four corners of <paramref name="Corner"/> pixels draw as they are and the runs and the middle
/// between them repeat, so a box of any size keeps whole pixels.
/// </summary>
/// <param name="X">The piece's left edge in the sheet.</param>
/// <param name="Y">The piece's top edge in the sheet.</param>
/// <param name="Width">Its width; the run between the corners is the length its marks repeat over.</param>
/// <param name="Height">Its height.</param>
/// <param name="Corner">The side of each corner.</param>
public readonly record struct SkinPiece(int X, int Y, int Width, int Height, int Corner);
