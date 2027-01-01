using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Lod;

/// <summary>
/// The quads one chunk-sized volume of a far-LOD region (four chunks a side in the outermost ring, see
/// <see cref="LodLevelSpec.GroupBlocks"/>) shows in one direction: group column (<paramref name="Ci"/>,
/// <paramref name="Cj"/>) of the region, group row <paramref name="Cy"/>, and <paramref name="Face"/>, a cube face for the
/// opaque mesh or <see cref="Water"/> for the volume's fluid. A region's groups lie in the order of its meshes, so
/// where a group's quads start is how many the groups before it in the same mesh hold. The opaque mesh goes slab by slab
/// (<see cref="LodRegion.SlabBlocks"/>), in each by face, and inside those the volumes follow their columns in Z order,
/// bottom up: a pass skips every slab out of view and every direction that faces away (<see cref="LodPiece"/>), any square
/// block of a piece's columns is one contiguous range, and a whole region is one.
/// </summary>
public readonly record struct LodGroup(byte Ci, byte Cj, short Cy, byte Face, ushort Quads)
{
    /// <summary>The <see cref="Face"/> of a volume's fluid, which lies in the region's water mesh.</summary>
    public const byte Water = FaceBucketEnds.Count;
}
