using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction;

/// <summary>
/// The row of a wide trunk one chop works on: the blocks beside the one hit, across the side of the trunk the player faces.
/// A hit's damage is shared out evenly over the whole row, so its cut runs along the trunk's face as one slit and the row
/// comes down together, in the time its blocks would have taken one by one. A trunk one block wide is a row of one, which
/// is chopped as any block. The local player's mining and a server judging its players' both find the row and deal to it
/// here. GL-free but for <see cref="TakeDown"/>'s world; main thread only.
/// </summary>
public static class ChopRow
{
    // How far short of its hardness, as a share of it, a block may be and still come down with the one mined: the two
    // counts of the same hits are summed in a different order
    private const float RoundingShare = 1e-3f;

    /// <summary>The side face (0..3, as <c>Chunk.CubeFaces</c>) a chop works across: the one hit, or, for a hit on a top or
    /// bottom, the one that looks back at a player aiming along <paramref name="aim"/>.</summary>
    public static int FaceOf(Vector3 normal, Vector3 aim)
    {
        var side = LeftClickAction.SideFaceOf(normal);
        if (side >= 0) return side;
        if (MathF.Abs(aim.X) > MathF.Abs(aim.Z)) return aim.X > 0f ? 2 : 3;
        return aim.Z > 0f ? 0 : 1;
    }

    /// <summary>
    /// The other cells of the row the block <paramref name="id"/> at the cell stands in, across the side face
    /// <paramref name="face"/>: every block of the same wide trunk to either side of it that no more of the trunk stands in
    /// front of. Empty for anything but a wide trunk's natural wood, limbs and buttresses growing out of it included.
    /// </summary>
    public static IReadOnlyList<(int X, int Y, int Z)> Beside(ChunkManager chunks, int x, int y, int z, ushort id,
        byte state, int face)
    {
        if (!IsTrunkCube(id, state) || chunks.IsUnbreakableAt(id, x, y, z)) return [];
        var row = new List<(int X, int Y, int Z)>();
        // Along X for a face looking down Z, along Z for one looking down X
        var first = face < 2 ? 2 : 0;
        for (var dir = first; dir <= first + 1; dir++)
        {
            var (cx, cz, from) = (x, z, state);
            while (true)
            {
                cx += TreeDirections.Dx[dir];
                cz += TreeDirections.Dz[dir];
                if (!Holds(chunks, (cx, y, cz), id, out var next) || !SameTrunk(from, next, dir)
                    || IsCovered(chunks, cx, y, cz, id, face) || chunks.IsUnbreakableAt(id, cx, y, cz))
                    break;
                row.Add((cx, y, cz));
                from = next;
            }
        }
        return row;
    }

    /// <summary>Deals <paramref name="damage"/> to each cell of <paramref name="row"/> still holding natural
    /// <paramref name="id"/> wood, always short of breaking it: a row comes down with the block mined
    /// (<see cref="TakeDown"/>). Returns whether any cut got deeper, so the row needs a remesh.</summary>
    public static bool Deal(ChunkManager chunks, IReadOnlyList<(int X, int Y, int Z)> row, ushort id, float damage, int face)
    {
        var deeper = false;
        foreach (var cell in row)
        {
            if (!Holds(chunks, cell, id, out var state)) continue;
            var total = MathF.Min(MinedDamage.Of(chunks, cell.X, cell.Y, cell.Z, id, state) + damage,
                MathF.BitDecrement(Mining.HardnessOf(id, state)));
            deeper |= MinedDamage.Keep(chunks, cell.X, cell.Y, cell.Z, id, state, total, face);
        }
        return deeper;
    }

    /// <summary>
    /// The mined block <paramref name="target"/>, still standing, is about to break: every block of its row that has taken
    /// as much breaks for <paramref name="player"/> first, so a tree the row fells falls from the block mined. One that was
    /// further behind (or is harder) stays, with what was left of the mined block dealt to it too.
    /// </summary>
    internal static void TakeDown(World world, PlayerContext player, IReadOnlyList<(int X, int Y, int Z)> row, Vector3 target,
        int face)
    {
        if (row.Count == 0) return;
        var chunks = world.GetChunkManager();
        var (x, y, z) = target.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return;
        var left = Mining.HardnessOf(id, state) - MinedDamage.Of(chunks, x, y, z, id, state);
        foreach (var cell in row)
        {
            if (!Holds(chunks, cell, id, out var cellState)) continue;
            var hardness = Mining.HardnessOf(id, cellState);
            if (MinedDamage.Of(chunks, cell.X, cell.Y, cell.Z, id, cellState) + left >= hardness * (1f - RoundingShare))
                world.Actions.BreakBlockFor(player, new Vector3(cell.X, cell.Y, cell.Z));
            else
                Deal(chunks, [cell], id, left, face);
        }
    }

    /// <summary>Whether the cell still holds natural wood of the row's own <paramref name="id"/>.</summary>
    internal static bool Holds(ChunkManager chunks, (int X, int Y, int Z) cell, ushort id, out byte state) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var found, out state) && found == id && IsTrunkCube(id, state);

    private static bool IsTrunkCube(ushort id, byte state) =>
        MinedDamage.IsNaturalWood(id, state) && WoodState.IsFullCube(state);

    // Neighbors in a wide trunk's footprint: one of them is a shell (only a wide trunk has any), and the other is not a limb
    // or a buttress growing out sideways from it
    private static bool SameTrunk(byte from, byte to, int dir)
    {
        if (!WoodState.IsShell(from) && !WoodState.IsShell(to)) return false;
        return !GrowsFrom(to, TreeDirections.Opposite(dir)) && !GrowsFrom(from, dir);
    }

    private static bool GrowsFrom(byte state, int parentDir) => !WoodState.IsShell(state) && WoodState.Parent(state) == parentDir;

    // Whether more of the trunk stands in front of the cell, so its face is not on the side chopped
    private static bool IsCovered(ChunkManager chunks, int x, int y, int z, ushort id, int face) =>
        Holds(chunks, (x + TreeDirections.Dx[face], y, z + TreeDirections.Dz[face]), id, out _);
}
