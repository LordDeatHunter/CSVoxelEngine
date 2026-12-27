using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The one resolver of a cell's boxes from the live world, shared by the raycast, the hover
/// outline, the break overlay and shape collision, so all of them agree with what
/// the mesher draws: tree wood follows its thickness and connections (<see cref="TreeWoodShape"/>),
/// layered snow its stack depth (<see cref="SnowShape"/>), a pane its arms (<see cref="PaneShape"/>), a pipe its arms
/// (<see cref="PipeShape"/>),
/// a shaped multiblock cell its piece of the structure (<see cref="MultiblockBoxes"/>), a big wheel's cell its piece of
/// the disc (<see cref="WheelShape"/>),
/// a facing block its facing (<see cref="BlockType.RotatedHitboxes"/>, plus the open bit of an
/// openable block, <see cref="DoorState"/>), a staged one its stage (<see cref="BlockType.StageHitboxes"/>), and everything else its
/// registered <see cref="BlockType.Hitboxes"/>. Only thin and beveled tree wood allocate.
/// </summary>
public static class BlockShape
{
    private static readonly BlockHitbox[] FullCube = [BlockHitbox.FullCube];

    /// <summary>Cell-local boxes of block <paramref name="id"/> at world cell (x, y, z), reading
    /// whatever state and neighbors its shape depends on through <paramref name="chunks"/>.</summary>
    public static BlockHitbox[] BoxesAt(ushort id, ChunkManager chunks, int x, int y, int z)
    {
        var type = BlockType.ById[id];
        if (type == null) return FullCube;
        if (BlockType.IsTreeWood(id)) return TreeWoodShape.GetBoxesAt(id, chunks, x, y, z);
        if (type.Renderer == BlockRenderer.SnowLayers)
            return SnowShape.GetBoxes(x, y, z, chunks.GetStateGlobal(x, y, z), type.StackMax);
        if (type.Renderer == BlockRenderer.Pane) return PaneShape.GetBoxesAt(chunks, x, y, z);
        if (type.Renderer == BlockRenderer.Beam) return BeamShape.GetBoxesAt(chunks, x, y, z);
        if (type.Renderer == BlockRenderer.Pipe) return PipeShape.GetBoxesAt(chunks, x, y, z);
        if (type.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
            return MultiblockBoxes.At(type, chunks.GetStateGlobal(x, y, z)) ?? type.Hitboxes;
        return BoxesOf(id, chunks.GetStateGlobal(x, y, z));
    }

    /// <summary>Cell-local boxes of block <paramref name="id"/> in <paramref name="state"/> wherever it stands, for a block
    /// whose shape reads no neighbor: what <see cref="BoxesAt"/> gives it, and what one not placed yet will have.</summary>
    public static BlockHitbox[] BoxesOf(ushort id, byte state)
    {
        if (WheelShape.IsWheelCell(id)) return WheelShape.BoxesOf(id, state);
        if (BlockType.ById[id] is not { } type) return FullCube;
        if (type.RotatedHitboxes is { } rotated) return rotated[BlockType.ShapeIndex(state, rotated.Length)];
        return type.StageHitboxes is { } staged ? staged[System.Math.Min((int)state, staged.Length - 1)] : type.Hitboxes;
    }

    /// <summary>
    /// Whether the block <paramref name="id"/> with <paramref name="state"/> at world cell (x, y, z) covers the
    /// top of the cell below it: it is solid in that state (a fluid, a plant, a thin snow layer is not) and
    /// one of its boxes (<see cref="BoxesAt"/>, so tree wood by its thickness, a slab by its half) fills the
    /// whole bottom face of the cell. A full cube and a bottom slab cover; a top slab, a beam, a pane, a
    /// thin trunk and air do not. Read by the random tick (grass dies under a cover, dirt under one is
    /// never grown over).
    /// </summary>
    public static bool CoversCellBelow(ushort id, byte state, ChunkManager chunks, int x, int y, int z)
    {
        if (!BlockType.IsSolidCell(id, state)) return false;
        // A full-thickness trunk covers whole even where its boxes bevel a corner
        if (BlockType.HoldsFullFace(id, state)) return true;
        foreach (var box in BoxesAt(id, chunks, x, y, z))
        {
            if (box.Min.Y <= 0f && box.Min.X <= 0f && box.Min.Z <= 0f && box.Max.X >= 1f && box.Max.Z >= 1f)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether the block <paramref name="id"/> with <paramref name="state"/> closes the upper half of the cell side it
    /// turns against <paramref name="normal"/>, the outward normal of the horizontal neighbor face it touches: a full
    /// cube, a stair's back, a top slab, a door panel lying on that side. A bottom slab, a fence, a plant and a fluid
    /// leave it open. Reads only the cell's own id and state, so the mesh threads can ask it of a snapshot.
    /// </summary>
    internal static bool ClosesUpperSide(ushort id, byte state, Vector3 normal)
    {
        if (!BlockType.IsSolidCell(id, state)) return false;
        if (BlockType.HoldsFullFace(id, state)) return true;
        var type = BlockType.ById[id]!;
        if (type.Renderer == BlockRenderer.SnowLayers) return state >= type.StackMax;
        BlockHitbox[] boxes;
        if (type.Renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
            boxes = MultiblockBoxes.At(type, state) ?? type.Hitboxes;
        else if (type.Renderer != BlockRenderer.Model)
            return false;
        else
            boxes = type.RotatedHitboxes is { } rotated
                ? rotated[BlockType.ShapeIndex(state, rotated.Length)]
                : type.Hitboxes;

        foreach (var box in boxes)
        {
            if (box.Min.Y > 0.5f || box.Max.Y < 1f) continue;
            var across = normal.X != 0f
                ? box.Min.Z <= 0f && box.Max.Z >= 1f
                : box.Min.X <= 0f && box.Max.X >= 1f;
            var touches = normal.X > 0f ? box.Min.X <= 0f
                : normal.X < 0f ? box.Max.X >= 1f
                : normal.Z > 0f ? box.Min.Z <= 0f
                : box.Max.Z >= 1f;
            if (across && touches) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether the block <paramref name="id"/> with <paramref name="state"/> at world cell (x, y, z) offers a whole,
    /// solid top face at the top of its cell, the mirror of <see cref="CoversCellBelow"/>: solid in that state and one
    /// of its boxes reaches the cell's top over the whole face. A full cube, a top slab and full-thickness tree wood
    /// do; a bottom slab, stairs, a fence, a pane, a plant and a fluid do not. Read by the snowfall (where a layer of
    /// snow can lie).
    /// </summary>
    public static bool FillsCellTop(ushort id, byte state, ChunkManager chunks, int x, int y, int z)
    {
        if (!BlockType.IsSolidCell(id, state)) return false;
        if (BlockType.HoldsFullFace(id, state)) return true;
        foreach (var box in BoxesAt(id, chunks, x, y, z))
        {
            if (box.Max.Y >= 1f && box.Min.X <= 0f && box.Min.Z <= 0f && box.Max.X >= 1f && box.Max.Z >= 1f)
                return true;
        }
        return false;
    }
}
