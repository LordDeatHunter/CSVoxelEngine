using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free search for the build a right-click meant, given the structure's pattern,
/// shared by the converter item's world hook and the tests.
///
/// <para>
/// The clicked cell is a block of the structure with nothing of the structure before the face that was hit, and the
/// volume extends <b>into</b> that face (away from the player). In a cube that is a cell of the front layer; a shape with
/// steps or gaps can be clicked on a deeper one too, the shallowest reading taken first. Which of the volumes that hold the
/// cell is taken is decided in
/// screen terms, "right" being the player's screen-right when looking
/// at the face and "down" the opposite of screen-up: the volume reaching farthest right wins, and
/// among those the one reaching farthest down. For a 2x2x2 that is the order right-down,
/// right-up, left-down, left-up over the four volumes the clicked corner belongs to. The first
/// candidate whose every cell holds what the pattern asks for wins, so building the structure and clicking any
/// of its front cells always converts it. The inside of a cube may be air instead, so a hollow shell qualifies; a cell
/// that is no part of the structure may hold anything, unless the pattern wants it empty.
/// </para>
/// <para>
/// The structure's opening ends up facing the player: on a side face that is the hit normal
/// itself, and on a top or bottom face (where the normal says nothing about where the player
/// stands) it is the player's own horizontal view direction, reversed.
/// </para>
/// </summary>
public static class MultiblockPlacement
{
    /// <summary>
    /// Finds the build of <paramref name="pattern"/> a click on <paramref name="clickedCell"/>'s
    /// <paramref name="hitNormal"/> face means, reading the world through
    /// <paramref name="blockAt"/> (an unloaded cell must read as air, i.e. never a block of the pattern).
    /// Returns the cell its anchor goes into as
    /// <paramref name="anchor"/> and the facing of the structure's front (an engine face index
    /// 0..3), or false when no candidate is built entirely as the pattern asks.
    /// </summary>
    public static bool TryFindVolume(Func<int, int, int, ushort> blockAt, MultiblockPattern pattern,
        Vector3 clickedCell, Vector3 hitNormal, Vector3 viewForward, out Vector3 anchor, out int facing)
    {
        anchor = Vector3.Zero;

        var normal = SnapToAxis(hitNormal);
        Vector3 screenUp;
        if (MathF.Abs(normal.Y) < 0.5f)
        {
            // A side face: the player looks at it along the normal, so screen-up is world up and
            // the opening faces straight back out of the face that was clicked.
            screenUp = Vector3.UnitY;
            facing = MultiblockShape.FacingOf(normal);
        }
        else
        {
            // A top or bottom face says nothing about where the player stands, so the view
            // direction supplies both the screen axis and the side the opening faces.
            var horizontal = SnapHorizontal(viewForward);
            screenUp = horizontal;
            facing = MultiblockShape.FacingOf(-horizontal);
        }

        if (facing < 0) return false;

        var right = Vector3.Cross(screenUp, normal);
        var depth = -normal;
        var extent = pattern.SizeAt(facing).Extent;
        var (rights, ups, deeps) = (Along(extent, right), Along(extent, screenUp), Along(extent, depth));
        var (clickX, clickY, clickZ) = VoxelCoords.BlockCellOf(clickedCell);

        // Where in the volume the clicked cell is: `deep` cells behind its face, `left` from its left edge, `below` from
        // its lower one. A volume reaching farther right or down holds the cell nearer its left or its upper edge
        for (var deep = 0; deep < deeps; deep++)
        for (var left = 0; left < rights; left++)
        for (var below = ups - 1; below >= 0; below--)
        {
            var (x, y, z) = VoxelCoords.BlockCellOf(
                FromEdge(right, left, rights) + FromEdge(screenUp, below, ups) + FromEdge(depth, deep, deeps));
            if (pattern.PartAt(facing, x, y, z) == null || CoversFace(pattern, facing, x, y, z, normal)
                || !Holds(blockAt, pattern, facing, clickX - x, clickY - y, clickZ - z))
                continue;
            var (ax, ay, az) = pattern.AnchorAt(facing);
            anchor = new Vector3(clickX - x + ax, clickY - y + ay, clickZ - z + az);
            return true;
        }

        facing = -1;
        return false;
    }

    // Whether the pattern has a cell of the structure right before the face, so the face could not have been clicked
    private static bool CoversFace(MultiblockPattern pattern, int facing, int x, int y, int z, Vector3 normal) =>
        pattern.PartAt(facing, x + (int)normal.X, y + (int)normal.Y, z + (int)normal.Z) != null;

    // Whether the volume whose low corner is the cell given holds what the pattern asks for in every cell
    private static bool Holds(Func<int, int, int, ushort> blockAt, MultiblockPattern pattern, int facing, int x, int y, int z)
    {
        var (ax, ay, az) = pattern.AnchorAt(facing);
        foreach (var part in pattern.CellsAt(facing))
        {
            var id = blockAt(x + ax + part.X, y + ay + part.Y, z + az + part.Z);
            if (id != part.Cell.Id && !(id == BlockType.Air && part.Cell.Optional)) return false;
        }
        foreach (var (dx, dy, dz) in pattern.EmptiesAt(facing))
            if (blockAt(x + ax + dx, y + ay + dy, z + az + dz) != BlockType.Air)
                return false;
        return true;
    }

    // How many cells the volume has along a unit axis, whichever way it points
    private static int Along(Vector3 extent, Vector3 axis) => (int)MathF.Round(MathF.Abs(Vector3.Dot(extent, axis)));

    // The offset, from the volume's low side, of the cell `step` cells along the axis from the side it starts at
    private static Vector3 FromEdge(Vector3 axis, int step, int cells) =>
        axis.X + axis.Y + axis.Z > 0f ? axis * step : -axis * (cells - 1 - step);

    /// <summary>The unit axis a vector points most strongly along.</summary>
    private static Vector3 SnapToAxis(Vector3 v)
    {
        var ax = MathF.Abs(v.X);
        var ay = MathF.Abs(v.Y);
        var az = MathF.Abs(v.Z);
        if (ax >= ay && ax >= az) return new Vector3(MathF.Sign(v.X), 0f, 0f);
        if (ay >= az) return new Vector3(0f, MathF.Sign(v.Y), 0f);
        return new Vector3(0f, 0f, MathF.Sign(v.Z));
    }

    /// <summary>The horizontal unit axis a view direction points most strongly along; zero when
    /// it is perfectly vertical, which leaves the caller without a facing.</summary>
    private static Vector3 SnapHorizontal(Vector3 v)
    {
        var ax = MathF.Abs(v.X);
        var az = MathF.Abs(v.Z);
        return ax >= az
            ? new Vector3(MathF.Sign(v.X), 0f, 0f)
            : new Vector3(0f, 0f, MathF.Sign(v.Z));
    }
}
