using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction.Ghosts;

/// <summary>
/// The multiblock a player asked their book to show in the world, GL-free. It follows the block they look at
/// until they fix it: that block is then the structure's front bottom left corner, the front turned toward where they
/// stood. It stays there until it is cancelled. Until it is fixed every cell is an outline, then the blocks still missing
/// show as themselves (<see cref="LookOf"/>). Local to one client and one visit of a world: never saved, never sent,
/// and it changes no block.
/// </summary>
public sealed class MultiblockGhost
{
    // The build's way back, away from the player, along one horizontal axis
    private (int X, int Z) _back = (0, -1);

    /// <summary>The build shown, or null for none.</summary>
    public MultiblockPattern? Pattern { get; private set; }

    /// <summary>The cell of the front bottom left corner, or null while the player looks at no block.</summary>
    public (int X, int Y, int Z)? Corner { get; private set; }

    /// <summary>Whether the corner was fixed by a click.</summary>
    public bool IsFixed { get; private set; }

    /// <summary>Whether a build is shown whose corner is still to be picked.</summary>
    public bool IsPending => Pattern != null && !IsFixed;

    /// <summary>Shows <paramref name="pattern"/>, its corner still to be picked.</summary>
    public void Show(MultiblockPattern pattern)
    {
        Cancel();
        Pattern = pattern;
    }

    /// <summary>Shows nothing any more.</summary>
    public void Cancel()
    {
        Pattern = null;
        Corner = null;
        IsFixed = false;
    }

    /// <summary>While the corner is still to be picked: moves it to the block looked at (null for none), the front turned
    /// toward a player looking along <paramref name="forward"/>.</summary>
    public void Follow((int X, int Y, int Z)? cell, Vector3 forward)
    {
        if (!IsPending) return;
        Corner = cell;
        _back = MathF.Abs(forward.X) >= MathF.Abs(forward.Z) ? (forward.X < 0f ? -1 : 1, 0) : (0, forward.Z < 0f ? -1 : 1);
    }

    /// <summary>Fixes the corner where it is; false when no block is looked at or it was fixed before.</summary>
    public bool Fix()
    {
        if (!IsPending || Corner == null) return false;
        IsFixed = true;
        return true;
    }

    /// <summary>Every cell of the build, how it stands and how it is drawn, reading the world through
    /// <paramref name="blockAt"/>; none while there is no corner.</summary>
    public IEnumerable<GhostSpot> Cells(Func<int, int, int, (ushort Id, byte State)> blockAt)
    {
        if (Pattern is not { } pattern || Corner is not { } corner) yield break;
        foreach (var (right, up, back) in pattern.Steps())
        {
            var wanted = pattern.CellAt(right, up, back);
            if (wanted.Kind == MultiblockCellKind.Outside) continue;
            // Right of a player who looks along the way back
            var x = corner.X - _back.Z * right + _back.X * back;
            var z = corner.Z + _back.X * right + _back.Z * back;
            var y = corner.Y + up;
            var (id, state) = blockAt(x, y, z);
            var stands = Judge(pattern, wanted, id, state);
            // A cell that has to stay empty is only shown while something is in it
            if (wanted.Kind == MultiblockCellKind.Empty && stands == GhostCell.Done) continue;
            yield return new GhostSpot((x, y, z), wanted.Id, stands, LookOf(stands, id));
        }
    }

    /// <summary>How a cell that stands so and holds block <paramref name="id"/> is drawn. A fixed build shows a missing block
    /// as itself, and one that is there not at all. A wrong block keeps its outline, since a block drawn inside it could not
    /// be seen, and so does a cell under a fluid, whose surface would hide the block.</summary>
    public GhostLook LookOf(GhostCell state, ushort id)
    {
        if (!IsFixed) return GhostLook.Outline;
        if (state == GhostCell.Done) return GhostLook.None;
        return state == GhostCell.Missing && !BlockType.IsFluid(id) ? GhostLook.Block : GhostLook.Outline;
    }

    /// <summary>How a cell that holds block <paramref name="id"/> stands against what the build wants there. The finished
    /// structure's own cells are done, and what a placed block would replace (water, grass) counts as empty where a block
    /// is wanted; a cell that must stay empty has to be air.</summary>
    public static GhostCell Judge(MultiblockPattern pattern, MultiblockPattern.Cell wanted, ushort id, byte state)
    {
        if (wanted.Kind == MultiblockCellKind.Empty) return id == BlockType.Air ? GhostCell.Done : GhostCell.Wrong;
        if (id == wanted.Id || id == pattern.Anchor.Id || id == pattern.Anchor.MultiblockPartId) return GhostCell.Done;
        if (id == BlockType.Air && wanted.Optional) return GhostCell.Done;
        return id == BlockType.Air || BlockType.IsFluid(id) || BlockType.IsReplaceableByPlacement(id, state)
            ? GhostCell.Missing
            : GhostCell.Wrong;
    }
}
