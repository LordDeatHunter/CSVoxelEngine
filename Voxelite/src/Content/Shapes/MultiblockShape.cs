using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The geometry of a multiblock's volume (<see cref="MultiblockPattern.Size"/>): how a point, a direction or a
/// whole baked model turns from the authored orientation (the structure's front on north, -Z) to any of the four
/// horizontal facings.
///
/// The rotation is a quarter turn about the vertical axis, after which the volume's low corner is at zero again. A square
/// footprint maps onto itself; any other swaps its width and depth (<see cref="VolumeSize.Turned"/>), as its cells do
/// (<see cref="MultiblockPattern.CellsAt"/>).
/// GL-free and pure, so the mesher, the content bake and the tests all share it.
/// </summary>
public static class MultiblockShape
{
    /// <summary>Edge length a cube of one block gets when its JSON names none: the 2x2x2 kiln.</summary>
    public const int DefaultSize = 2;

    /// <summary>Smallest legal edge length of a cube; a one-cell structure is just a block.</summary>
    public const int MinSize = 2;

    /// <summary>Most cells along any side of an ordinary structure: each offset from the volume's low corner is stored in two
    /// bits of the state byte (see <see cref="Multiblock.EncodeState"/>), so 0..3.</summary>
    public const int MaxSize = 4;

    /// <summary>Most cells along the front of a long one, which is then at most <see cref="MaxLongHeight"/> cells high and
    /// <see cref="MaxSize"/> deep (<see cref="Multiblock.EncodeLongState"/>).</summary>
    public const int MaxLength = 8;

    /// <inheritdoc cref="MaxLength"/>
    public const int MaxLongHeight = 2;

    /// <summary>Whether a drawn structure of <paramref name="size"/> cells fits a state byte one way or the other.</summary>
    public static bool Fits(VolumeSize size) =>
        size.Largest <= MaxSize || (size.X <= MaxLength && size.Y <= MaxLongHeight && size.Z <= MaxSize);

    /// <summary>Whether <paramref name="size"/> is a legal edge length of a cube.</summary>
    public static bool IsValidSize(int size) => size is >= MinSize and <= MaxSize;

    /// <summary>
    /// Rotates a point in the volume's local space (its low corner at 0) from the authored north facing to
    /// <paramref name="facing"/>.
    /// </summary>
    public static Vector3 RotatePoint(Vector3 local, int facing, VolumeSize size) =>
        HorizontalFacing.RotatePoint(local, facing, size.X, size.Z);

    /// <summary>The same in a cube of <paramref name="size"/> cells.</summary>
    public static Vector3 RotatePoint(Vector3 local, int facing, int size) =>
        HorizontalFacing.RotatePoint(local, facing, size);

    /// <summary>
    /// Rotates a direction the same way <see cref="RotatePoint"/> rotates a point: the same
    /// quarter turns without the translation that keeps the volume in place.
    /// </summary>
    public static Vector3 RotateDirection(Vector3 direction, int facing) =>
        HorizontalFacing.RotateDirection(direction, facing);

    /// <summary>Outward normal of the structure's front for a facing, i.e. the engine face
    /// normal of that face index (north -Z = 0, south +Z = 1, west -X = 2, east +X = 3).</summary>
    public static Vector3 FrontNormal(int facing) => Chunk.CubeFaces[facing].normal;

    /// <summary>
    /// Facing whose <see cref="FrontNormal"/> a normal points along, from its dominant
    /// horizontal axis; -1 when the normal is vertical (there is no vertical facing).
    /// </summary>
    public static int FacingOf(Vector3 normal) => HorizontalFacing.FacingOf(normal);

    /// <summary>
    /// Pre-rotates a whole baked model of a <paramref name="size"/> volume to <paramref name="facing"/> and measures it
    /// from the cell that draws it, <paramref name="anchor"/> from the low corner (<see cref="MultiblockPattern.AnchorAt"/>),
    /// so the mesher only indexes an array instead of transforming quads per cell
    /// (see <see cref="HorizontalFacing.RotateModel(BakedModel, int, float, float, Vector3)"/>).
    ///
    /// Every output quad has <c>IsFullFace</c> cleared: the per-corner AO path indexes its
    /// neighbor deltas by <see cref="Chunk.CubeFaces"/> corner order, which a rotated quad's
    /// corners no longer follow, so a multiblock quad must always shade flat (the bake
    /// additionally rejects a full-face quad on a multiblock model, so facing 0 shades the same).
    /// A multiblock carries no cullface, so the one the shared rotation turns never applies.
    /// </summary>
    public static BakedModel Rotate(BakedModel model, int facing, VolumeSize size, (int X, int Y, int Z) anchor = default) =>
        HorizontalFacing.RotateModel(model, facing, size.X, size.Z, -new Vector3(anchor.X, anchor.Y, anchor.Z));
}
