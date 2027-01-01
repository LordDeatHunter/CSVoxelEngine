using System;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free placement rules shared by the block-editing paths and the tests: which cell a
/// placement aimed at a hit face fills, and what it may write over. Aiming at a stack that opts
/// in (<c>replaceableByPlacement</c>, layered snow) fills that stack's own cell and discards it,
/// so a block placed against a partial drift rests on the ground instead of hovering a layer
/// above it. Only a non-solid cell can be taken over; see
/// <see cref="BlockType.IsReplaceableByPlacement"/>.
/// </summary>
public static class Placement
{
    /// <summary>The cell a placement of <paramref name="placedId"/> aimed at <paramref name="hit"/> fills: the neighbor
    /// across the hit face, or the hit cell itself when it holds a stack that block may take over
    /// (<see cref="TakesOver"/>). <paramref name="hit"/> is the integral cell the raycast reported.</summary>
    public static Vector3 TargetCell(Vector3 hit, Vector3 normal, ushort targetId, byte targetState, ushort placedId) =>
        TakesOver(targetId, targetState, placedId) ? hit : hit + normal;

    /// <summary>
    /// Whether placing <paramref name="placedId"/> discards the block already in the cell: one flagged
    /// <c>replaceableByPlacement</c> while it is not solid. A flower or another plant with an item of its own gives way
    /// only to a solid block built where it stands, never to another flower, a torch or a rope, which would only delete
    /// it; undergrowth and snow, which have no item, give way to anything. Null asks for a solid block.
    /// </summary>
    public static bool TakesOver(ushort existingId, byte existingState, ushort? placedId) =>
        BlockType.IsReplaceableByPlacement(existingId, existingState)
        && (placedId is not { } placed || BlockType.IsSolid(placed) || BlockType.ById[existingId] is not { HasItem: true });

    /// <summary>Whether a placement of <paramref name="placedId"/> may write into a cell that already holds a block: air, a
    /// fluid it displaces, or a stack it takes over (<see cref="TakesOver"/>; no id asks for a solid block).
    /// Anything else occupies the cell and the caller keeps its item. An unbreakable cell is never written over (the load rules already
    /// refuse a fluid or replaceable unbreakable block; the check keeps the rule in this one place
    /// for placement and falling-block landing alike).</summary>
    public static bool CanOccupy(ushort existingId, byte existingState, ushort? placedId = null) =>
        existingId == 0
        || (!BlockType.IsUnbreakable(existingId)
            && (BlockType.IsFluid(existingId) || TakesOver(existingId, existingState, placedId)));

    /// <summary>
    /// The block and state a placement of <paramref name="blockId"/> against a face with outward
    /// normal <paramref name="normal"/> writes. A block with a wall variant
    /// (<see cref="BlockType.WallBlockId"/>, a torch) stays itself on top of a block, becomes the
    /// wall variant on a side, facing along the normal so it leans away from the wall (the facing
    /// is the normal's face index, which puts the wall behind its front, see
    /// <see cref="BlockSupport"/>), and is refused under a ceiling, where nothing could hold it. A
    /// placement that takes over the hit cell itself (<paramref name="fillsHitCell"/>, a partial
    /// snow drift) stands on the floor whatever face was hit, since that face is no wall. A block that is its own wall
    /// variant (<see cref="BlockType.SupportAttached"/>, a curtain of vines) only goes against a side. Every
    /// other block places as itself with <paramref name="state"/>. Returns false when refused.
    /// </summary>
    public static bool TryMount(ushort blockId, byte state, Vector3 normal, bool fillsHitCell,
        out ushort placedId, out byte placedState)
    {
        placedId = blockId;
        // Mounted on whichever face was hit; one that takes over the hit cell stands on the floor
        if (BlockType.ById[blockId] is { FacesAny: true })
        {
            placedState = fillsHitCell ? (byte)FaceMount.Up : FaceMount.StateFor(normal);
            return true;
        }
        placedState = BlockType.ById[blockId]?.HangsOrStands == true ? (byte)(normal.Y > .5f ? 1 : 0) : state;
        var hangsOnWall = BlockType.ById[blockId]?.SupportAttached == true;
        if (hangsOnWall && fillsHitCell) return false;
        var wall = hangsOnWall ? blockId : BlockType.ById[blockId]?.WallBlockId ?? 0;
        if (wall == 0 || fillsHitCell || (normal.Y > 0.5f && !hangsOnWall)) return true;
        if (normal.Y < -0.5f) return false;

        var facing = HorizontalFacing.FacingOf(normal);
        if (facing < 0) return false;
        placedId = wall;
        placedState = (byte)facing;
        return true;
    }

    /// <summary>
    /// <see cref="TryMount(ushort, byte, Vector3, bool, out ushort, out byte)"/> for a placement made
    /// looking along <paramref name="viewDirection"/>: a placed block that takes its facing from the
    /// look (<see cref="BlockType.FacingFromLook"/>, stairs) faces <see cref="LookFacing"/> of it (or back at the player
    /// with <see cref="BlockType.FacesViewer"/>, a chest),
    /// whatever face was hit; one whose stages are its quarter turns (<see cref="BlockType.StageFromLook"/>, a root
    /// channel) starts in <see cref="LookStage"/> of it, and another staged one in its <see cref="PlacedStageOf"/>.
    /// Everything else mounts exactly as the overload without a look.
    /// </summary>
    public static bool TryMount(ushort blockId, byte state, Vector3 normal, bool fillsHitCell, Vector3 viewDirection,
        out ushort placedId, out byte placedState)
    {
        if (!TryMount(blockId, state, normal, fillsHitCell, out placedId, out placedState)) return false;
        if (BlockType.ById[placedId] is { AxisFromFace: true } log)
        {
            placedState = LogState(log, normal);
            return true;
        }

        placedState = BlockType.ById[placedId] is { StageFromLook: true }
            ? LookStage(viewDirection)
            : PlacedStageOf(placedId, placedState);
        if (BlockType.ById[placedId] is { FacingFromLook: true } type)
        {
            var facing = LookFacing(viewDirection);
            // Facings pair up north/south and west/east, so the half turn toward the player flips the low bit
            placedState = (byte)(type.FacesViewer ? facing ^ 1 : facing);
        }
        return true;
    }

    /// <summary>The state a placed <paramref name="blockId"/> starts with: the stage its file plants it in
    /// (<see cref="BlockType.PlacedStage"/>, an open flower), else <paramref name="state"/>.</summary>
    public static byte PlacedStageOf(ushort blockId, byte state) =>
        BlockType.ById[blockId] is { PlacedStage: > 0 } type ? type.PlacedStage : state;

    /// <summary>The quarter turn (0..3, clockwise from above, 0 the world's +x) that points along the player's look, as
    /// <see cref="LookFacing"/> reads it.</summary>
    public static byte LookStage(Vector3 viewDirection) => LookFacing(viewDirection) switch
    {
        3 => 0,
        1 => 1,
        2 => 2,
        _ => 3,
    };

    /// <summary>
    /// The state a log placed against a face with outward normal <paramref name="normal"/> starts with: a floor or ceiling
    /// stands it upright (a trunk's detached state, or bit 2 of a hollow log's facing); a wall lays it along that wall's
    /// normal, pointing out of the wall (a trunk's <see cref="WoodState.LyingX"/> or <see cref="WoodState.LyingZ"/>, a
    /// hollow log's facing, whose north and south run along Z, a squared timber's stage). The player's own facing never
    /// matters.
    /// </summary>
    public static byte LogState(BlockType log, Vector3 normal)
    {
        var facing = HorizontalFacing.FacingOf(normal);
        var upright = facing < 0;
        if (log.Renderer == BlockRenderer.TreeWood)
            return upright ? WoodState.Detached : facing < 2 ? WoodState.LyingZ : WoodState.LyingX;
        if (log.StageCount > 0)
            return (byte)(upright ? 0 : facing < 2 ? 1 : 2);

        return (byte)(upright ? UprightHollow : facing);
    }

    /// <summary>The state of a hollow log standing upright: bit 2 over a facing, picking one of its four upright shapes.</summary>
    public const byte UprightHollow = 4;

    /// <summary>
    /// The horizontal facing a look along <paramref name="viewDirection"/> points at: the dominant
    /// horizontal axis of the look with its vertical part ignored, so looking down at the floor
    /// still faces the way the player is turned. A look straight up or down faces north.
    /// </summary>
    public static int LookFacing(Vector3 viewDirection)
    {
        var facing = HorizontalFacing.FacingOf(new Vector3(viewDirection.X, 0f, viewDirection.Z));
        return facing < 0 ? 0 : facing;
    }
}
