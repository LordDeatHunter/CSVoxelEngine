using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// How near steam a machine is (plans/TODO.md P-19), GL-free and authoritative, the one rule of what a boiler steams: a
/// steam engine gets steam while it touches a cell of a steaming boiler, an alembic while its cauldron touches one or gas
/// pipes bring it (<see cref="SteamPipes"/>). A boiler steams while it is lit (a kiln whose profile is <c>Boiler</c>,
/// tracked by <see cref="KilnManager"/>, so it burns fuel like any kiln) with water at it: a water cell (a fluid
/// that does not glow) against any cell of the boiler, or a fluid pipe that brings water to one (<c>FluidPipeManager.SuppliesWater</c>). The water is never used up.
/// </summary>
public static class SteamSupply
{
    /// <summary>Whether the steam engine at <paramref name="engine"/> gets steam; <paramref name="pipedWater"/> says
    /// whether a fluid pipe waters a cell.</summary>
    public static bool Steams(ChunkManager chunks, KilnManager kilns, (int X, int Y, int Z) engine,
        Func<(int X, int Y, int Z), bool> pipedWater) =>
        Touching(chunks, kilns, engine, pipedWater) == SteamReach.Steams;

    /// <summary>How near steam the alembic whose cauldron is at <paramref name="lower"/> is: by a boiler against the
    /// cauldron, else by the gas pipes that reach into either half.</summary>
    public static SteamReach AtAlembic(ChunkManager chunks, KilnManager kilns, (int X, int Y, int Z) lower,
        Func<(int X, int Y, int Z), bool> pipedWater, SteamPipes pipes)
    {
        var touching = Touching(chunks, kilns, lower, pipedWater);
        if (touching == SteamReach.Steams) return touching;
        var piped = pipes.At(chunks, lower, cell => OfBoiler(chunks, kilns, cell, pipedWater));
        return piped > touching ? piped : touching;
    }

    // The nearest to steam any boiler against the cell is
    private static SteamReach Touching(ChunkManager chunks, KilnManager kilns, (int X, int Y, int Z) at,
        Func<(int X, int Y, int Z), bool> pipedWater)
    {
        var best = SteamReach.NoBoiler;
        foreach (var (dx, dy, dz) in Logistics.SideRoles.Faces)
        {
            var reach = OfBoiler(chunks, kilns, (at.X + dx, at.Y + dy, at.Z + dz), pipedWater);
            if (reach > best) best = reach;
            if (best == SteamReach.Steams) break;
        }
        return best;
    }

    // How near steam the boiler the cell belongs to is (NoBoiler for any other cell)
    private static SteamReach OfBoiler(ChunkManager chunks, KilnManager kilns, (int X, int Y, int Z) cell,
        Func<(int X, int Y, int Z), bool> pipedWater)
    {
        if (!Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out var facing, out var type)
            || type?.Kiln is not { Boiler: true })
            return SteamReach.NoBoiler;
        if (kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z) is not { Lit: true }) return SteamReach.Unlit;
        return Watered(chunks, anchor, facing, type, pipedWater) ? SteamReach.Steams : SteamReach.Dry;
    }

    // Water against any cell of the boiler from outside it, or piped to one
    private static bool Watered(ChunkManager chunks, Vector3 anchor, int facing, BlockType boiler,
        Func<(int X, int Y, int Z), bool> pipedWater)
    {
        var (ax, ay, az) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        foreach (var part in boiler.Multiblock!.CellsAt(facing))
        {
            var cell = (ax + part.X, ay + part.Y, az + part.Z);
            if (pipedWater(cell)) return true;
            foreach (var (dx, dy, dz) in Logistics.SideRoles.Faces)
            {
                if (!chunks.TryGetCell(cell.Item1 + dx, cell.Item2 + dy, cell.Item3 + dz, out var id, out _)) continue;
                if (BlockType.IsWater(id)) return true;
            }
        }
        return false;
    }
}
