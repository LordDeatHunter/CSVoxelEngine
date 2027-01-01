using System;
using VoxelEngine.Data;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// How the chunk mesher bakes canopy leaves (the blocks with a fringe tile,
/// <see cref="BlockType.HasFringe"/>): the Leaves graphics setting, mirrored here so the mesh
/// threads read it without reaching into the UI. <see cref="Fancy"/> (the default) is the full look: cutout
/// faces kept between neighboring leaves so the crown reads solid through the texture holes, plus the bushy
/// <see cref="LeafFringe"/> fins. <see cref="Fast"/> drops the fins, culls a leaf face against another fringe leaf
/// like a solid block, and flags the remaining faces <see cref="Vertex.OpaqueFoliageAlpha"/> so the
/// world fragment fills their holes with the leaf color (as it does for far LOD crowns) instead of
/// showing the now hollow crown through them. <see cref="Balanced"/> is that closed crown with the fancy fins kept, so
/// its outline stays bushy. The blades hanging off turf (<see cref="GrassSkirt"/>) and the turf on the blocks beside it
/// (<see cref="TopSpread"/>) come and go with the fins
/// (<see cref="GrowsFringe"/>). Client-side only: the style changes the mesh, never a cell.
/// Changing it takes a remesh of every chunk that holds what it changes (<see cref="Apply"/>).
/// </summary>
public static class LeafStyle
{
    public const int Fast = 0, Balanced = 1, Fancy = 2;

    /// <summary>The styles' names in the settings menu, by value.</summary>
    public static readonly string[] Names = ["Fast", "Balanced", "Fancy"];

    private static volatile int _current = Fancy;

    /// <summary>The style leaves mesh with (see the class summary).</summary>
    public static int Current
    {
        get => _current;
        set => _current = value;
    }

    /// <summary>Whether this style grows the loose greenery: the leaf fringe fins, the grass skirts and the spreading turf
    /// (any but fast).</summary>
    internal static bool GrowsFringe => Current != Fast;

    /// <summary>The style an on/off fancy leaves switch stands for (old settings files, <c>fancyleaves=on|off</c>).</summary>
    public static int FromFancy(bool fancy) => fancy ? Fancy : Fast;

    /// <summary>The style called <paramref name="name"/> (case ignored); false when there is none.</summary>
    public static bool TryParse(string name, out int style)
    {
        style = Array.FindIndex(Names, n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        return style >= 0;
    }

    /// <summary>Sets the style and, when it changed, remeshes the leaves of <paramref name="chunks"/>, and the turf if its skirts come or go
    /// (<see cref="ChunkManager.RemeshFoliage"/>; null when no world is live, which then meshes with
    /// it from the start). Main thread.</summary>
    public static void Apply(int style, ChunkManager? chunks)
    {
        if (Current == style) return;
        var grew = GrowsFringe;
        Current = style;
        var remeshed = chunks?.RemeshFoliage(turf: GrowsFringe != grew) ?? 0;
        Log.WriteLine($"Leaves: {Names[style].ToLowerInvariant()} ({remeshed} chunks to remesh)");
    }

    /// <summary>Whether the face of <paramref name="type"/> toward <paramref name="neighbor"/> is
    /// hidden by a closed style (any but fancy): both are fringe leaves, so the face is inside the crown.</summary>
    internal static bool Hides(BlockType type, ushort neighbor) =>
        Current != Fancy && type.HasFringe && BlockType.ById[neighbor] is { HasFringe: true };

    /// <summary>The alpha byte of a cube-face vertex of <paramref name="type"/>: the opaque-foliage
    /// flag on a fringe leaf in a closed style, the one-sided flag on a one-sided translucent block
    /// (<see cref="BlockType.OneSided"/>, ice), otherwise the plain 255.</summary>
    internal static byte FaceAlpha(BlockType type) =>
        type.OneSided ? Vertex.OneSidedAlpha
        : Current != Fancy && type.HasFringe ? Vertex.OpaqueFoliageAlpha : (byte)255;

    /// <summary>Whether a chunk storage of these ids may hold a block a style change alters: canopy leaves, and with
    /// <paramref name="turf"/> a block with a grass skirt or one that spreads (<see cref="TopSpread"/>)
    /// (conservative: <see cref="ChunkBlocks.IdSpan"/> may list stale ids).</summary>
    internal static bool MayHoldFoliage(ReadOnlySpan<ushort> ids, bool turf)
    {
        foreach (var id in ids)
            if (BlockType.ById[id] is { } type && (type.HasFringe || (turf && (type.HasSkirt || type.Spreads))))
                return true;
        return false;
    }
}
