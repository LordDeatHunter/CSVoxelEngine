using VoxelEngine.Content.Structures;

namespace VoxelEngine.Content.Dungeons;

/// <summary>
/// A rope shaft lined with <see cref="Wall"/> dropping from <see cref="Entrance"/>, a template of kind
/// <see cref="StructureKind.Entrance"/> stood on the ground over it, into the entry room; the <see cref="Rope"/> hangs from
/// the entrance's <see cref="Anchor"/> layer, the first solid cell over its center column. <see cref="LinkOutposts"/> is the
/// share of the abandoned outposts the same shaft also drops into (<c>OutpostShafts</c>). Immutable.
/// </summary>
public sealed record ShaftAccess(StructureTemplate Entrance, int Anchor, ushort Wall, ushort Rope, float LinkOutposts = 0f)
    : DungeonAccess
{
    /// <inheritdoc />
    public override int Reach => Entrance.Half;
}
