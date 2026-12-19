using System;
using VoxelEngine.Data;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// How the chunk mesher bakes canopy leaves (the blocks with a fringe tile,
/// <see cref="BlockType.HasFringe"/>): the Fancy Leaves graphics setting, mirrored here so the mesh
/// threads read it without reaching into the UI. Fancy (the default) is the full look: cutout faces
/// kept between neighboring leaves so the crown reads solid through the texture holes, plus the bushy
/// <see cref="LeafFringe"/> fins. Fast drops the fins, culls a leaf face against another fringe leaf
/// like a solid block, and flags the remaining faces <see cref="Vertex.OpaqueFoliageAlpha"/> so the
/// world fragment fills their holes with the leaf color (as it does for far LOD crowns) instead of
/// showing the now hollow crown through them. Client-side only: it changes the mesh, never a cell.
/// Changing it takes a remesh of every chunk that holds leaves (<see cref="Apply"/>).
/// </summary>
public static class LeafStyle
{
    private static volatile bool _fancy = true;

    /// <summary>Whether leaves mesh the fancy way (see the class summary).</summary>
    public static bool Fancy
    {
        get => _fancy;
        set => _fancy = value;
    }

    /// <summary>Sets the style and, when it changed, remeshes the leaves of <paramref name="chunks"/>
    /// (<see cref="ChunkManager.RemeshFoliage"/>; null when no world is live, which then meshes with
    /// it from the start). Main thread.</summary>
    public static void Apply(bool fancy, ChunkManager? chunks)
    {
        if (Fancy == fancy) return;
        Fancy = fancy;
        var remeshed = chunks?.RemeshFoliage() ?? 0;
        Log.WriteLine($"Leaves: {(fancy ? "fancy" : "fast")} ({remeshed} chunks to remesh)");
    }

    /// <summary>Whether the face of <paramref name="type"/> toward <paramref name="neighbor"/> is
    /// hidden by the fast style: both are fringe leaves, so the face is inside the crown.</summary>
    internal static bool Hides(BlockType type, ushort neighbor) =>
        !Fancy && type.HasFringe && BlockType.ById[neighbor] is { HasFringe: true };

    /// <summary>The alpha byte of a cube-face vertex of <paramref name="type"/>: the opaque-foliage
    /// flag on a fringe leaf in the fast style, the one-sided flag on a one-sided translucent block
    /// (<see cref="BlockType.OneSided"/>, ice), otherwise the plain 255.</summary>
    internal static byte FaceAlpha(BlockType type) =>
        type.OneSided ? Vertex.OneSidedAlpha
        : !Fancy && type.HasFringe ? Vertex.OpaqueFoliageAlpha : (byte)255;

    /// <summary>Whether a chunk storage of these ids may hold a block the style changes
    /// (conservative: <see cref="ChunkBlocks.IdSpan"/> may list stale ids).</summary>
    internal static bool MayHoldFoliage(ReadOnlySpan<ushort> ids)
    {
        foreach (var id in ids)
            if (BlockType.ById[id] is { HasFringe: true })
                return true;
        return false;
    }
}
