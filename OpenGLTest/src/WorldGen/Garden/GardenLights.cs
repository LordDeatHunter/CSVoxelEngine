using System;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Where a garden's lights hang, so that no floor cell is dark: lamps (amber bellflowers, some on glowfruit vines) on a lattice
/// under the ceilings, let down to <see cref="LampRows"/> rows over the floor, and torches along the walls. A puzzle room's
/// lamps stay two rows higher, over the puzzle, and the climb room's against its ceiling, where nobody can climb them past
/// the puzzle; a second row of torches lights its walls instead. The boss hall has torches on its walls and
/// pillars, glowfruit vines with a lamp at their ends down every side of a pillar from under its splayed top, one cluster of lamps in the
/// middle, and all over its ceiling lamps hung close under it and low over the floor by turns, or both would be black.
/// </summary>
internal static class GardenLights
{
    /// <summary>The highest a lamp hangs over the floor.</summary>
    internal const int LampRows = 5;

    private const int PuzzleLampRows = 7;
    private const int TorchRow = 3;
    private const int TallTorchRow = 8;
    private const int HallTorchRow = 4;
    private const int HallLampRows = 7;
    private const int HallLampSpread = 3;
    // The rows under the hall's ceiling its high lamps hang, those over its floor the low ones do, and how far apart
    private const int HallCeilingLampDrop = 2;
    private const int HallLowLampRows = 6;
    private const int HallCeilingLampSpacing = 7;
    private const int PillarLampRows = 6;
    private const int PillarReach = 2;

    /// <summary>The row a lamp of the space hangs in.</summary>
    internal static int LampY(GardenSpace space) => space.FloorY + Math.Min(space.Height, space switch
    {
        { Kind: GardenSpaceKind.BossHall } => HallLampRows,
        { IsTall: true } => space.Height,
        { Purpose: GardenRoomPurpose.Puzzle } => PuzzleLampRows,
        _ => LampRows,
    });

    /// <summary>Whether a lamp hangs in the space's column.</summary>
    internal static bool IsLampColumn(GardenLayout layout, GardenSpace space, int u, int v) => space.Kind switch
    {
        GardenSpaceKind.Stair => false,
        GardenSpaceKind.BossHall => IsHallLampColumn(layout, u, v),
        _ => IsOnLattice(u - space.Box.U0, space.Box.Width, GardenConfig.LampSpacing)
             && IsOnLattice(v - space.Box.V0, space.Box.Depth, GardenConfig.LampSpacing),
    };

    /// <summary>Whether one of the boss hall's lamps hangs in the column: a small cross in its middle.</summary>
    internal static bool IsHallLampColumn(GardenLayout layout, int u, int v)
    {
        var du = Math.Abs(u - layout.BossHall.Box.CenterU);
        var dv = Math.Abs(v - layout.BossHall.Box.CenterV);
        return (du == 0 && dv is 0 or HallLampSpread) || (dv == 0 && du == HallLampSpread);
    }

    /// <summary>Whether a torch hangs in the cell, and the local way it leans, off its wall.</summary>
    internal static bool TryTorch(GardenLayout layout, GardenSpace space, int u, int y, int v, out int du, out int dv)
    {
        du = 0;
        dv = 0;
        switch (space.Kind)
        {
            case GardenSpaceKind.Stair:
                return TryStairTorch(layout, space, u, y, v, out du, out dv);
            case GardenSpaceKind.BossHall when y == space.FloorY + HallTorchRow:
                return TryPillarTorch(layout, u, v, out du, out dv) || TryWallTorch(layout, space, u, v, out du, out dv);
            case GardenSpaceKind.Room or GardenSpaceKind.Hub or GardenSpaceKind.Treasury when y == space.FloorY + TorchRow:
                return TryWallTorch(layout, space, u, v, out du, out dv);
            case GardenSpaceKind.Room when space.IsTall && y == space.FloorY + TallTorchRow:
                return TryWallTorch(layout, space, u, v, out du, out dv);
            default:
                return false;
        }
    }

    private static bool TryWallTorch(GardenLayout layout, GardenSpace space, int u, int v, out int du, out int dv)
    {
        var box = space.Box;
        du = u == box.U0 ? 1 : u == box.U1 ? -1 : 0;
        dv = v == box.V0 ? 1 : v == box.V1 ? -1 : 0;
        // Along a wall, never in a corner
        if ((du == 0) == (dv == 0)) return false;
        var spot = du != 0
            ? IsOnLattice(v - box.V0, box.Depth, GardenConfig.TorchSpacing)
            : IsOnLattice(u - box.U0, box.Width, GardenConfig.TorchSpacing);
        return spot && !GardenDressing.IsDoorLane(layout, space, u, v, margin: 1);
    }

    /// <summary>What hangs in the cell from the splayed top of one of the boss hall's pillars, at the middle of each of its
    /// sides: a string of glowing fruit, a lamp at its end; air for any other cell.</summary>
    internal static ushort PillarStringAt(GardenLayout layout, GardenSpace space, int u, int y, int v)
    {
        var lampY = space.FloorY + PillarLampRows;
        if (space.Kind != GardenSpaceKind.BossHall || y < lampY || y > space.CeilingY - 2
            || !TryPillarTorch(layout, u, v, out _, out _)) return BlockType.Air;
        return y == lampY ? GardenPalette.Bellflower : GardenPalette.GlowfruitVine;
    }

    /// <summary>What hangs in the cell from the boss hall's ceiling, over the fight: a lamp close under it on a glowing vine,
    /// or low over the floor on a long one; air for any other cell, and where the rounded ceiling comes down that far.</summary>
    internal static ushort CeilingLampAt(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        if (space.Kind != GardenSpaceKind.BossHall || y < space.FloorY + HallLowLampRows) return BlockType.Air;
        int du = u - space.Box.U0, dv = v - space.Box.V0;
        if (!IsOnLattice(du, space.Box.Width, HallCeilingLampSpacing) || !IsOnLattice(dv, space.Box.Depth, HallCeilingLampSpacing))
            return BlockType.Air;
        var isLow = (du / HallCeilingLampSpacing + dv / HallCeilingLampSpacing) % 2 != 0;
        var lampY = isLow ? space.FloorY + HallLowLampRows : space.CeilingY - HallCeilingLampDrop;
        if (y < lampY || GardenRelief.IsWhole(site, space, u, y, v) || GardenRelief.IsWhole(site, space, u, lampY, v))
            return BlockType.Air;
        return y == lampY ? GardenPalette.Bellflower : isLow ? GardenPalette.HangingVine : GardenPalette.GlowfruitVine;
    }

    private static bool TryPillarTorch(GardenLayout layout, int u, int v, out int du, out int dv)
    {
        foreach (var (pu, pv) in layout.Pillars)
        {
            du = u - pu;
            dv = v - pv;
            if ((du == 0 && Math.Abs(dv) == PillarReach) || (dv == 0 && Math.Abs(du) == PillarReach))
            {
                du = Math.Sign(du);
                dv = Math.Sign(dv);
                return true;
            }
        }
        du = 0;
        dv = 0;
        return false;
    }

    // On the shaft's walls, three rows over every step and landing at the middles of the three sides without a doorway
    private static bool TryStairTorch(GardenLayout layout, GardenSpace shaft, int u, int y, int v, out int du, out int dv)
    {
        const int ring = 3;
        var doorU = GardenDressing.DoorSideOf(layout, shaft);
        int cu = u - shaft.Box.CenterU, cv = v - shaft.Box.CenterV;
        du = 0;
        dv = 0;
        if (!((cu == -doorU * ring && cv == 0) || (cu == 0 && Math.Abs(cv) == ring))) return false;
        Span<int> surfaces = stackalloc int[4];
        var count = GardenStair.SurfacesAt(shaft, doorU, cu, cv, surfaces);
        for (var i = 0; i < count; i++)
        {
            if (y != surfaces[i] + TorchRow) continue;
            du = -Math.Sign(cu);
            dv = -Math.Sign(cv);
            return true;
        }
        return false;
    }

    // Whether offset `at` of a run `length` long is one of its evenly spread spots, no farther than `spacing` apart and at
    // most half of that from either end
    private static bool IsOnLattice(int at, int length, int spacing)
    {
        if (at < 0 || at >= length) return false;
        var spots = (length + spacing - 1) / spacing;
        var spot = at * spots / length;
        return (2 * spot + 1) * length / (2 * spots) == at;
    }
}
